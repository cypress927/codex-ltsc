using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Microsoft.Win32.SafeHandles;

internal static class Collector
{
    const string MapNamespace = "http://schemas.microsoft.com/appx/2010/blockmap";
    const string FileHashNamespace = "http://schemas.microsoft.com/appx/2021/blockmap";
    const int BlockSize = 65536;
    const string AppVC = "app/VCRUNTIME140.dll";
    const string SwiftVC = "app/resources/cua_node/bin/node_modules/@oai/sky/bin/windows/swift/x64/VCRUNTIME140.dll";
    const string NodeVC = "runtime/dependencies/node/bin/vcruntime140.dll";
    static readonly DateTimeOffset Stamp = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly char[] Invalid = Path.GetInvalidFileNameChars();
    static readonly byte[] Empty = new byte[0];

    sealed class Item
    {
        public string Source;
        public string Name;
        public long Size;
        public XmlElement Map;
    }

    // The stock .NET Framework path limit may be shorter than a deployed package path.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share,
        IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder buffer,
        uint capacity, uint flags);

    static FileStream Open(string path)
    {
        SafeFileHandle handle = CreateFileW(path, 0x80000000, FileShare.Read, IntPtr.Zero,
            FileMode.Open, 0x08000000, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            var resolved = new StringBuilder(path.Length + 2);
            uint n = GetFinalPathNameByHandleW(handle, resolved, (uint)resolved.Capacity, 0);
            if (n == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (n >= resolved.Capacity || !path.Equals(resolved.ToString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.T("安装目录中存在重定向的文件。", "A file in the installation folder points to another location."));
            return new FileStream(handle, FileAccess.Read, BlockSize, false);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    static void CheckName(string name)
    {
        foreach (string part in name.Split('/'))
        {
            if (part.Length == 0 || part.Length > 255 || part.EndsWith(".", StringComparison.Ordinal)
                || part.EndsWith(" ", StringComparison.Ordinal) || part.IndexOfAny(Invalid) >= 0)
                throw new InvalidDataException(L.T("安装包包含无效的文件路径。", "The package contains an invalid path."));
            string device = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (device == "CON" || device == "AUX" || device == "PRN" || device == "NUL"
                || device == "CONIN$" || device == "CONOUT$"
                || (device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal)
                    || device.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".IndexOf(device[3]) >= 0))
                throw new InvalidDataException(L.T("安装包包含系统保留的文件名。", "The package contains a file name reserved by Windows."));
        }
    }

    static void ReadMap(string root, bool runtime, Dictionary<string, Item> files)
    {
        string folder = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        if (folder.Length < 3 || folder[1] != ':' || folder[2] != '\\')
            throw new InvalidDataException(L.T("需要本机安装的应用目录。", "The source app must be installed on a local drive."));
        folder = @"\\?\" + folder;
        var xml = new XmlDocument { XmlResolver = null };
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            MaxCharactersInDocument = 64 * 1024 * 1024,
            IgnoreComments = true, IgnoreProcessingInstructions = true, IgnoreWhitespace = true
        };
        using (var stream = Open(folder + "AppxBlockMap.xml"))
        using (var reader = XmlReader.Create(stream, settings))
            xml.Load(reader);
        XmlElement map = xml.DocumentElement;
        if (map == null || map.NamespaceURI != MapNamespace || map.LocalName != "BlockMap"
            || map.GetAttribute("HashMethod") != "http://www.w3.org/2001/04/xmlenc#sha256")
            throw new InvalidDataException(L.T("无法识别安装包的 SHA-256 校验清单。", "The package has an unrecognized SHA-256 block map."));
        foreach (XmlNode node in map.ChildNodes)
        {
            var file = node as XmlElement;
            if (file == null || file.NamespaceURI != MapNamespace || file.LocalName != "File")
                throw new InvalidDataException(L.T("安装包的文件清单格式不正确。", "The package file list is malformed."));
            string name = file.GetAttribute("Name").Replace('\\', '/');
            CheckName(name);
            if (runtime ? !(name.StartsWith("dependencies/", StringComparison.OrdinalIgnoreCase)
                            || name.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("runtime.json", StringComparison.OrdinalIgnoreCase))
                        : !name.StartsWith("app/", StringComparison.OrdinalIgnoreCase))
                continue;
            string dest = runtime ? "runtime/" + name : name;
            long size;
            if (files.ContainsKey(dest) || !long.TryParse(file.GetAttribute("Size"), NumberStyles.None,
                CultureInfo.InvariantCulture, out size))
                throw new InvalidDataException(L.T("安装包存在重复路径或无效大小：", "Duplicate path or invalid file size for ") + dest);
            files.Add(dest, new Item { Source = folder + name.Replace('/', '\\'),
                Name = dest, Size = size, Map = file });
        }
    }

    static void Require(Dictionary<string, Item> files, params string[] names)
    {
        foreach (string name in names)
        {
            Item entry;
            if (!files.TryGetValue(name, out entry) || entry.Size == 0)
                throw new InvalidDataException(L.T("安装包缺少必要文件：", "Missing required file ") + name);
        }
    }

    static void CheckPayload(SourceInfo source, Dictionary<string, Item> files)
    {
        if (String.IsNullOrEmpty(source.GuiExe) || source.GuiExe.Contains("/") || source.GuiExe.Contains("\\")
            || !source.GuiExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T("应用程序入口无效。", "The desktop executable name is invalid."));
        Require(files, "app/" + source.GuiExe, "app/resources/app.asar", "app/resources/codex.exe",
            "app/resources/rg.exe", "app/icudtl.dat", "app/resources.pak");
        if (source.GuiExe.Equals("ChatGPT.exe", StringComparison.OrdinalIgnoreCase)
            || files.ContainsKey("app/owl-shell-runtime.json") || files.ContainsKey("app/chrome.dll"))
            Require(files, "app/chrome.dll", "app/chrome_elf.dll", "app/resources/owl-app.ini",
                "app/resources/webview.asar");
        if (source.RuntimeRoot != null)
            Require(files, "runtime/runtime.json", "runtime/dependencies/node/bin/node.exe",
                "runtime/dependencies/python/python.exe", "runtime/dependencies/native/git/cmd/git.exe",
                "runtime/dependencies/native/powershell/pwsh.exe");
        if (!files.ContainsKey(AppVC))
        {
            Item vc;
            if (files.TryGetValue(SwiftVC, out vc) || files.TryGetValue(NodeVC, out vc))
                files.Add(AppVC, new Item { Source = vc.Source, Name = AppVC, Size = vc.Size, Map = vc.Map });
            else if (files.ContainsKey("app/resources/native/computer-use-app-icons.node"))
                throw new InvalidDataException(L.T("安装包中找不到所需的 x64 VCRUNTIME140.dll。",
                    "The package is missing the required x64 VCRUNTIME140.dll."));
        }
        if (files.ContainsKey(AppVC)) Require(files, AppVC);
        foreach (string name in files.Keys)
            for (int i = name.IndexOf('/'); i >= 0; i = name.IndexOf('/', i + 1))
                if (files.ContainsKey(name.Substring(0, i)))
                    throw new InvalidDataException(L.T("安装包中的文件和文件夹重名：", "A file and folder share the same path in ") + name);
    }

    static bool IsX64(byte[] block, int length)
    {
        if (length < 64 || block[0] != 'M' || block[1] != 'Z') return false;
        int pe = BitConverter.ToInt32(block, 60);
        return pe >= 64 && pe <= length - 6 && BitConverter.ToUInt32(block, pe) == 0x4550
            && BitConverter.ToUInt16(block, pe + 4) == 0x8664;
    }

    static InvalidDataException Mismatch(Item file)
    {
        return new InvalidDataException(L.T("安装文件与校验清单不符，请确认应用更新已完成：",
            "File verification failed. Wait for any app update to finish and retry.\r\n") + file.Name);
    }

    public static void Write(SourceInfo source, ZipArchive archive, StringBuilder inventory, Action<int, string> report)
    {
        var files = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        report(0, L.T("正在读取应用校验清单…", "Reading the app block map…"));
        ReadMap(source.AppRoot, false, files);
        if (source.RuntimeRoot != null)
        {
            report(0, L.T("正在读取运行环境校验清单…", "Reading the runtime block map…"));
            ReadMap(source.RuntimeRoot, true, files);
        }
        CheckPayload(source, files);
        var names = new List<string>(files.Keys);
        names.Sort(StringComparer.Ordinal);
        long total = 0, done = 0;
        foreach (Item item in files.Values) total = checked(total + item.Size + 8192);
        var timer = Stopwatch.StartNew();
        var block = new byte[BlockSize];
        using (var partHash = new SHA256Cng())
        using (var wholeHash = new SHA256Cng())
        {
            for (int index = 0; index < names.Count; index++)
            {
                Item item = files[names[index]];
                var entry = archive.CreateEntry(item.Name, CompressionLevel.Fastest);
                entry.LastWriteTime = Stamp;
                wholeHash.Initialize();
                using (var src = Open(item.Source))
                using (var dst = entry.Open())
                {
                    if (src.Length != item.Size) throw Mismatch(item);
                    long remaining = item.Size;
                    string fileHash = null;
                    foreach (XmlNode node in item.Map.ChildNodes)
                    {
                        var el = node as XmlElement;
                        if (el == null || fileHash != null) throw Mismatch(item);
                        if (el.LocalName == "FileHash" && el.NamespaceURI == FileHashNamespace)
                        {
                            fileHash = el.GetAttribute("Hash");
                            continue;
                        }
                        if (el.LocalName != "Block" || el.NamespaceURI != MapNamespace || remaining == 0)
                            throw Mismatch(item);
                        // Block/@Size is the compressed length in MSIX, not the source read size.
                        int count = (int)Math.Min(remaining, BlockSize);
                        for (int pos = 0; pos < count;)
                        {
                            int n = src.Read(block, pos, count - pos);
                            if (n == 0) throw Mismatch(item);
                            pos += n;
                        }
                        if (el.GetAttribute("Hash") != Convert.ToBase64String(partHash.ComputeHash(block, 0, count)))
                            throw Mismatch(item);
                        if (remaining == item.Size && item.Name.Equals(AppVC, StringComparison.OrdinalIgnoreCase)
                            && !IsX64(block, count)) throw Mismatch(item);
                        wholeHash.TransformBlock(block, 0, count, block, 0);
                        dst.Write(block, 0, count);
                        remaining -= count;
                        done += count;
                        if (timer.ElapsedMilliseconds >= 100)
                        {
                            string stage = item.Name.StartsWith("runtime/", StringComparison.Ordinal)
                                ? L.T("正在校验并打包运行环境", "Verifying and packing the runtime")
                                : L.T("正在校验并打包应用", "Verifying and packing the app");
                            report((int)(999.0 * done / total), stage + " (" + (index + 1) + "/" + names.Count + ")");
                            timer.Restart();
                        }
                    }
                    if (remaining != 0 || src.ReadByte() != -1) throw Mismatch(item);
                    wholeHash.TransformFinalBlock(Empty, 0, 0);
                    byte[] digest = wholeHash.Hash;
                    if (fileHash != null && fileHash != Convert.ToBase64String(digest)) throw Mismatch(item);
                    inventory.Append(BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant())
                        .Append("  ").Append(item.Name).Append('\n');
                    done += 8192;
                }
            }
        }
        report(1000, String.Format(L.T("已完成校验和打包，共 {0} 个文件。", "Verified and packed {0} files."), names.Count));
    }
}
