using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

// An ordinary ZIP with absolute offsets, preceded by an asInvoker Win32 installer.
// Digest covers the full ZIP and its central directory. It detects damaged copies,
// not malicious replacements of this unsigned program.
internal static class Package {
    internal const int Offset = 65536;
    internal const int HashPosition = Offset - 32;
    internal const string Launcher = "Start Codex.exe";
    internal const string Doctor = "CodexDoctor.exe";
    internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    internal static readonly DateTimeOffset Stamp = new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);

    internal static string Hex(byte[] data) {
        return BitConverter.ToString(data).Replace("-", "").ToLowerInvariant();
    }

    internal static byte[] Digest(Stream file, Action<int,string> report) {
        if (file.Length <= Offset) throw new InvalidDataException(L.T("迁移包不完整，请重新复制。","Incomplete package. Copy the file again."));
        file.Position = Offset;
        byte[] buffer = new byte[1024*1024];
        using (var hash = new SHA256Cng()) {
            int n;
            while ((n = file.Read(buffer,0,buffer.Length)) > 0) {
                hash.TransformBlock(buffer,0,n,null,0);
                report((int)(file.Position * 1000 / file.Length), L.T("正在计算 SHA-256 校验值","Computing SHA-256 checksum"));
            }
            hash.TransformFinalBlock(buffer,0,0);
            return hash.Hash;
        }
    }

    internal static void UseUtf8Streams() {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),Utf8) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(),Utf8) { AutoFlush = true });
    }

    internal static string Verify(Stream file, Action<int,string> report) {
        byte[] expected = new byte[32];
        file.Position = HashPosition;
        if (file.Read(expected,0,32) != 32 || Hex(expected) != Hex(Digest(file,report)))
            throw new InvalidDataException(L.T("迁移包校验失败。请从新电脑重新复制完整文件。","Checksum failed. Copy the entire package again."));
        file.Position = 0;
        return Hex(expected);
    }

    internal static string ReadText(ZipArchive archive, string name) {
        var e = archive.GetEntry(name);
        if (e == null || e.Length > 512) throw new InvalidDataException(L.T("缺少或无效的文件 ","Missing or invalid file  ") + name);
        using (var r = new StreamReader(e.Open(),Utf8)) return r.ReadToEnd().Trim();
    }

    internal static string CheckLayout(ZipArchive archive) {
        Version version;
        if (!Version.TryParse(ReadText(archive,"version.txt"),out version) || version.Revision < 0)
            throw new InvalidDataException(L.T("无法识别 Codex 版本。","Invalid Codex version."));
        string gui = ReadText(archive,"desktop.txt");
        if (gui != "ChatGPT.exe" && gui != "Codex.exe") throw new InvalidDataException(L.T("不支持的启动文件。","Unsupported desktop executable."));
        foreach (var s in new[] { Launcher, Doctor, "app/" + gui, "app/resources/codex.exe", "app/resources/app.asar",
                                 "inventory/files.sha256" }) {
            var e = archive.GetEntry(s);
            if (e == null || e.Length <= 0) throw new InvalidDataException(L.T("迁移包缺少必要文件 ","Missing required file  ") + s);
        }
        return version.ToString();
    }
}
