using System;
using System.IO;
using System.Text;

// Offline checks for the desktop's own Node runtime. The optional office runtime
// has a separate Node installation, so a passing office test cannot replace these.
internal static class DoctorExtensions {
    private const string Bin = @"app\resources\cua_node\bin";
    private const string Marker = "CODEX_EXTENSION_CHECK_OK";
    private const string Header = @"
'use strict';
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const bin = path.dirname(process.execPath), resources = path.resolve(bin, '../..');
const bundled = require('node:module').createRequire(process.execPath);
function resolveLocal(name) {
  const file = bundled.resolve(name);
  assert(file.startsWith(path.join(bin, 'node_modules') + path.sep));
  return file;
}
const read = (...parts) => fs.readFileSync(path.join(...parts));
const json = (...parts) => JSON.parse(read(...parts).toString('utf8'));
function parseOnly(file) {
  const text = read(file).toString('utf8');
  assert(text.trim().length);
  new (require('node:vm').SourceTextModule)(text);
}
(async () => {
";

    private static bool Present(string path) {
        try { return File.Exists(path) && new FileInfo(path).Length > 0; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static void Files(DoctorContext c, string id, string label, params string[] files) {
        foreach (string file in files) {
            if (!Present(Path.Combine(c.Root, file))) {
                c.Skip("ext." + id, label, L.T("此版本缺少对应文件或文件不可读。",
                    "Files are unavailable or unreadable in this build."));
                return;
            }
        }
        c.Found("ext." + id, label, L.T("文件存在，未加载桌面原生模块。",
            "Files present. Desktop native modules were not loaded."));
    }

    private static void Probe(DoctorContext c, string id, string label,
                              string required, string script, string detail) {
        string node = Path.Combine(c.Root, Bin, "node.exe");
        if (!Present(node) || (required != null && !Present(required))) {
            c.Skip("ext." + id, label, L.T("未找到随桌面程序提供的 Node.js 或相应组件。",
                "The desktop Node.js runtime or this component is unavailable."));
            return;
        }
        c.Check("ext." + id, label, delegate {
            string file = "ext-" + id + ".cjs";
            File.WriteAllText(Path.Combine(c.Work, file), Header + script +
                "\nconsole.log('" + Marker + "');\n})().catch(() => { process.exitCode = 1; });\n",
                new UTF8Encoding(false));
            string result = c.Run(node, new[] {
                "--no-global-search-paths", "--experimental-vm-modules", file,
                c.Runtime ?? ""
            }, 25);
            if (Array.IndexOf(result.Split('\r', '\n'), Marker) < 0)
                throw new InvalidOperationException(L.T("未收到测试完成标记。", "The probe did not confirm completion."));
            return detail;
        });
    }

    private static void Plugins(DoctorContext c, string resources) {
        const string catalogue = @"
const root = path.join(pack === 'openai-bundled' ? resources : process.argv[2], 'plugins', pack);
const market = json(root, '.agents/plugins/marketplace.json');
assert.equal(market.name, pack);
assert(Array.isArray(market.plugins) && market.plugins.length);
const names = new Set();
for (const entry of market.plugins) {
  const name = entry.name;
  assert(typeof name === 'string' && /^[a-z0-9][a-z0-9._-]*$/i.test(name) && !names.has(name));
  assert.equal(entry.source.source, 'local');
  assert.equal(entry.source.path, './plugins/' + name);
  assert.equal(json(root, 'plugins', name, '.codex-plugin/plugin.json').name, name);
  names.add(name);
}
";
        const string index = @".agents\plugins\marketplace.json";
        string appPlugins = Path.Combine(resources, @"plugins\openai-bundled", index);
        Probe(c, "plugins", L.T("内置插件目录", "Bundled plugin catalog"), appPlugins,
            "const pack = 'openai-bundled';\n" + catalogue,
            L.T("本地插件路径和清单名称一致。", "Local plugin paths match their manifests."));

        string label = L.T("工具运行时插件目录", "Primary runtime plugin catalog");
        if (String.IsNullOrEmpty(c.Runtime))
            c.Skip("ext.runtime-plugins", label, L.T("未提供工具运行时。", "Primary runtime unavailable."));
        else
            Probe(c, "runtime-plugins", label,
                Path.Combine(c.Runtime, @"plugins\openai-primary-runtime", index),
                "const pack = 'openai-primary-runtime';\n" + catalogue,
                L.T("已核对工具插件目录及各插件清单。", "Checked the runtime catalog against each plugin manifest."));

        // Verify the archive signatures with the supplied keys, without executing plugins.
        // This check cannot independently establish the provenance of those keys.
        Probe(c, "signatures", L.T("插件包签名", "Plugin archive signatures"),
            Path.Combine(resources, @"plugin-signatures\openai-bundled\receipt.json"), @"
const crypto = require('node:crypto');
const folder = path.join(resources, 'plugin-signatures/openai-bundled');
const receipt = json(folder, 'receipt.json');
assert.equal(receipt.algorithm, 'RSA_PKCS1_SHA256');
const market = json(resources, 'plugins/openai-bundled/.agents/plugins/marketplace.json');
const names = new Set(market.plugins.map(x => x.name));
assert(names.size && names.size === receipt.plugins.length);
for (const item of receipt.plugins) {
  assert(/^[a-z0-9][a-z0-9._-]*$/i.test(item.plugin) && names.delete(item.plugin));
  const dir = path.join(folder, item.plugin);
  const meta = json(dir, 'plugin.signature.json'), archive = read(dir, 'plugin.tar.gz');
  assert.equal(meta.algorithm, receipt.algorithm);
  assert.equal(meta.key_id, receipt.key_id);
  assert.equal(archive.length, item.archive_bytes);
  assert.equal(crypto.createHash('sha256').update(archive).digest('hex'), item.sha256);
  assert.equal(meta.sha256, item.sha256);
  const key = {key:read(dir,'public-key.der'), format:'der', type:'spki', padding:crypto.constants.RSA_PKCS1_PADDING};
  assert(crypto.verify('RSA-SHA256', archive, key, Buffer.from(meta.signature, 'base64')));
}
assert.equal(names.size, 0);
", L.T("已核对 SHA-256，并使用包内公钥验证签名。",
       "Checked SHA-256 digests and signatures against the included keys."));
    }

    internal static void Run(DoctorContext c) {
        string bin = Path.Combine(c.Root, Bin), resources = Path.Combine(c.Root, @"app\resources");
        string repl = Path.Combine(bin, "node_repl.exe");
        string label = L.T("node_repl 启动", "node_repl startup");
        if (!Present(repl))
            c.Skip("ext.repl", label, L.T("此版本缺少 node_repl。", "node_repl is absent from this build."));
        else c.Check("ext.repl", label, delegate {
            string output = c.Run(repl, new[] { "--help" }, 15);
            if (output.IndexOf("node_repl", StringComparison.OrdinalIgnoreCase) < 0 ||
                output.IndexOf("--help", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException(L.T("未识别到帮助文本。", "Unexpected help output."));
            return L.T("已读取帮助信息，未启动交互会话。", "Read CLI help without opening a session.");
        });

        Plugins(c, resources);
        // Resolve and parse automation scripts only. Do not link or evaluate those modules.
        Probe(c, "cua", L.T("Computer Use 脚本语法", "Computer Use script syntax"),
            Path.Combine(bin, @"node_modules\@oai\cua-repl\package.json"), @"
for (const module of ['@oai/cua-repl', '@oai/cua', '@oai/sky']) parseOnly(resolveLocal(module));
", L.T("已解析三个入口文件，未执行桌面操作。", "Parsed three entry points without controlling the desktop."));
        Probe(c, "browser", L.T("内置浏览器脚本和 WebAssembly", "In-app browser scripts and WebAssembly"),
            Path.Combine(bin, @"node_modules\@oai\browser-desktop\package.json"), @"
const client = resolveLocal('@oai/browser-desktop'), dir = path.dirname(client);
parseOnly(client);
parseOnly(resolveLocal('@oai/browser-desktop/service'));
parseOnly(path.join(dir, 'browser-service-core.mjs'));
const wasm = require('node:zlib').brotliDecompressSync(read(dir, 'browser-accessibility.wasm.br'));
assert(WebAssembly.validate(wasm) && WebAssembly.validate(read(dir, 'zxing_reader.wasm')));
", L.T("脚本语法和两个 WASM 模块校验通过，未打开浏览器。",
       "Parsed scripts and validated two WASM modules without opening a browser."));
        Files(c, "bridge", L.T("桌面与浏览器原生模块", "Desktop and browser native modules"),
            @"app\resources\native\computer-use-app-icons.node", @"app\resources\native\browser-use-peer-authorization.node");
        Files(c, "desktop-db", L.T("桌面端 SQLite 原生模块", "Desktop SQLite native module"),
            @"app\resources\app.asar.unpacked\node_modules\better-sqlite3\build\Release\better_sqlite3.node");
        Probe(c, "node-sqlite", L.T("桌面 Node.js 内存数据库", "Desktop Node.js in-memory database"), null, @"
const db = new (require('node:sqlite').DatabaseSync)(':memory:');
try {
  db.exec('CREATE TABLE sample (n INTEGER); INSERT INTO sample VALUES (17), (25)');
  assert.equal(db.prepare('SELECT sum(n) AS n FROM sample').get().n, 42);
} finally { db.close(); }
", L.T("node:sqlite 写入并查询了两条样例记录。", "Inserted and queried two sample rows with node:sqlite."));
        Probe(c, "level", L.T("浏览器本地存储", "Browser storage dependency"),
            Path.Combine(bin, @"node_modules\classic-level\package.json"), @"
const {ClassicLevel} = require(resolveLocal('classic-level'));
const db = new ClassicLevel(fs.mkdtempSync(path.join(process.cwd(), 'level-')));
try {
  await db.put('sample', '42');
  await db.close();
  await db.open();
  assert.equal(await db.get('sample'), '42');
} finally { await db.close(); }
", L.T("已写入、关闭并重新读取临时 LevelDB。", "Wrote, closed and reopened a temporary LevelDB database."));
        Probe(c, "png", L.T("桌面工具 PNG 编解码", "Desktop tools PNG codec"),
            Path.Combine(bin, @"node_modules\sharp\package.json"), @"
const sharp = require(resolveLocal('sharp')), {PNG} = require(resolveLocal('pngjs'));
const png = await sharp({create:{width:1,height:1,channels:3,background:'#3271fa'}}).png().toBuffer();
assert.deepEqual([...PNG.sync.read(png).data], [50,113,250,255]);
", L.T("已使用 Sharp 和 PNGJS 生成并复核合成像素。", "Encoded and verified a synthetic pixel with Sharp and PNGJS."));
    }
}
