using System;
using System.IO;
using System.Text;

// Each check uses a separate interpreter so one broken extension cannot hide other results.
internal static class DoctorTools
{
    private const string Python = @"python\python.exe";
    private const string Node = @"node\bin\node.exe";
    private const string Renderer = @"native\poppler\Library\bin\pdftoppm.exe";
    private const string Marker = "CODEX_TOOL_CHECK_OK";
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    // Resolve packages relative to the bundled node.exe, never the caller's workspace.
    private const string NodeStart = @"
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(process.execPath, '..', '..');
const bundled = require('node:module').createRequire(path.join(root, 'package.json'));
function resolvePackage(name) {
  const resolved = bundled.resolve(name);
  assert.ok(resolved.startsWith(path.join(root, 'node_modules') + path.sep));
  return resolved;
}
(async () => {
";

    private static bool Available(DoctorContext c, string id, string label)
    {
        if (!String.IsNullOrEmpty(c.Runtime)) return true;
        c.Skip("tools." + id, label, L.T("未找到随包运行环境。", "No bundled runtime was found."));
        return false;
    }

    private static void Script(DoctorContext c, string id, string label, string interpreter,
                               string code, string detail, int timeout = 30)
    {
        if (!Available(c, id, label)) return;
        c.Check("tools." + id, label, delegate {
            bool js = interpreter == Node;
            string script = "tools-" + id + (js ? ".cjs" : ".py");
            string text = js
                ? NodeStart + code + "\nconsole.log('" + Marker + "');\n})().catch(() => { process.exitCode = 1; });\n"
                : code + "\nprint('" + Marker + "')\n";
            File.WriteAllText(Path.Combine(c.Work, script), text, Utf8);
            var args = js ? new[] { "--no-global-search-paths", script } : new[] { "-I", "-B", script };
            string output = c.Run(Path.Combine(c.Runtime, "dependencies", interpreter), args, timeout);
            // Libraries may print warnings or paths. Only accept the fixed success token.
            if (Array.IndexOf(output.Split('\r', '\n'), Marker) < 0)
                throw new InvalidOperationException(L.T("未收到测试完成标记。", "The test did not confirm completion."));
            return detail;
        });
    }

    private static void Poppler(DoctorContext c)
    {
        string label = L.T("Poppler 页面渲染", "Poppler page rendering");
        if (!Available(c, "poppler", label)) return;
        if (!File.Exists(Path.Combine(c.Work, "tools-report.pdf"))) {
            c.Skip("tools.poppler", label, L.T("未生成测试 PDF。", "The PDF fixture was not created."));
            return;
        }
        c.Check("tools.poppler", label, delegate {
            c.Run(Path.Combine(c.Runtime, "dependencies", Renderer),
                new[] { "-q", "-singlefile", "-r", "72", "tools-report.pdf", "tools-page" }, 30);

            // At 72 dpi each PDF point maps to one pixel. Check the raw PPM output
            // independently of Pillow or any viewer installed on the destination PC.
            byte[] pixels = File.ReadAllBytes(Path.Combine(c.Work, "tools-page.ppm"));
            const string header = "P6\n100 100\n255\n";
            int left = header.Length + 3 * (50 * 100 + 20);
            int right = header.Length + 3 * (50 * 100 + 80);
            if (pixels.Length != header.Length + 100 * 100 * 3 ||
                Encoding.ASCII.GetString(pixels, 0, header.Length) != header ||
                pixels[left] < 220 || pixels[left + 1] > 35 || pixels[left + 2] > 35 ||
                pixels[right] > 35 || pixels[right + 1] > 35 || pixels[right + 2] < 220)
                throw new InvalidOperationException(L.T("渲染后的尺寸或像素颜色不符。",
                    "The rendered page has incorrect dimensions or pixel colors."));
            return L.T("已核对 100 × 100 像素页面的红蓝色块。", "Verified red and blue regions on a 100 × 100 pixel page.");
        });
    }

    internal static void Run(DoctorContext c)
    {
        Script(c, "python", L.T("Python 数据分析", "Python data analysis"), Python, @"
import numpy as np
import pandas as pd
data = pd.DataFrame({'key': ['a', 'b', 'a'], 'value': np.array([7, 3, 11])})
totals = data.groupby('key')['value'].sum()
assert totals.to_dict() == {'a': 18, 'b': 3}
assert np.dot(totals.to_numpy(), [2, 2]) == 42
", L.T("NumPy 矩阵运算和 pandas 分组汇总通过。", "Verified a NumPy dot product and pandas grouped totals."));

        Script(c, "node", L.T("Node.js 文件处理", "Node.js file handling"), Node, @"
const zlib = require('node:zlib');
const original = {values: [17, 25], text: '中文'};
fs.writeFileSync('tools-data.gz', zlib.gzipSync(JSON.stringify(original)));
const restored = zlib.gunzipSync(fs.readFileSync('tools-data.gz')).toString('utf8');
assert.deepEqual(JSON.parse(restored), original);
", L.T("已压缩、读取并还原 UTF-8 数据。", "Compressed, read and restored UTF-8 data."));

        Script(c, "artifact", L.T("Artifact Tool 公式计算", "Artifact Tool formula calculation"), Node, @"
const url = require('node:url').pathToFileURL(resolvePackage('@oai/artifact-tool'));
const { Workbook, FileBlob, SpreadsheetFile } = await import(url);
const workbook = Workbook.create();
const sheet = workbook.worksheets.add('Probe');
sheet.getRange('A1:B1').values = [[17, 25]];
sheet.getRange('C1').formulas = [['=SUM(A1:B1)']];
assert.equal(sheet.getRange('C1').values[0][0], 42);
const file = await SpreadsheetFile.exportXlsx(workbook);
await file.save('tools-artifact.xlsx');
const saved = await SpreadsheetFile.importXlsx(await FileBlob.load('tools-artifact.xlsx'));
assert.equal(saved.worksheets.getItem('Probe').getRange('C1').values[0][0], 42);
", L.T("已计算 SUM 并重新导入 XLSX，结果为 42。", "Calculated SUM and verified 42 after XLSX reimport."), 90);

        Script(c, "xlsx", L.T("XLSX 工作簿", "XLSX workbook"), Python, @"
import xlsxwriter
from openpyxl import load_workbook
with xlsxwriter.Workbook('tools-data.xlsx') as book:
    sheet = book.add_worksheet('Orders')
    sheet.write_row('A1', ['Units', 'Price', 'Total'])
    sheet.write_row('A2', [6, 7])
    sheet.write_formula('C2', '=A2*B2', None, 42)
book = load_workbook('tools-data.xlsx')
sheet = book['Orders']
assert [cell.value for cell in sheet[2]] == [6, 7, '=A2*B2']
book.close()
", L.T("XlsxWriter 写入的数据和公式已用 openpyxl 复核。",
       "Verified XlsxWriter data and formula with openpyxl."));

        Script(c, "docx", L.T("DOCX 文档", "DOCX document"), Python, @"
from docx import Document
doc = Document()
doc.add_heading('Sample', level=1)
doc.add_paragraph('中文 sample')
table = doc.add_table(rows=1, cols=2)
table.cell(0, 0).text = 'Total'
table.cell(0, 1).text = '42'
doc.save('tools-doc.docx')
saved = Document('tools-doc.docx')
assert saved.paragraphs[1].text == '中文 sample'
assert saved.tables[0].cell(0, 1).text == '42'
", L.T("已写入并重新读取中英文段落和表格。", "Wrote and reopened bilingual text and a table."));

        Script(c, "pptx", L.T("PPTX 演示文稿", "PPTX presentation"), Python, @"
from pptx import Presentation
from pptx.util import Inches
deck = Presentation()
slide = deck.slides.add_slide(deck.slide_layouts[6])
box = slide.shapes.add_textbox(Inches(1), Inches(1), Inches(4), Inches(1))
box.text = 'Result 42'
deck.save('tools-slides.pptx')
saved = Presentation('tools-slides.pptx')
assert len(saved.slides) == 1
shape = saved.slides[0].shapes[0]
assert shape.text == 'Result 42' and shape.width == Inches(4)
", L.T("已重新打开幻灯片并核对文本和形状尺寸。", "Reopened a slide and verified text and shape size."));

        Script(c, "pdf", L.T("PDF 生成与提取", "PDF creation and extraction"), Python, @"
from reportlab.pdfgen.canvas import Canvas
from pypdf import PdfReader
canvas = Canvas('tools-report.pdf', pagesize=(100, 100))
canvas.setFillColorRGB(1, 0, 0)
canvas.rect(0, 0, 50, 80, stroke=0, fill=1)
canvas.setFillColorRGB(0, 0, 1)
canvas.rect(50, 0, 50, 80, stroke=0, fill=1)
canvas.setFont('Helvetica', 8)
canvas.drawString(5, 85, 'Result 42')
canvas.showPage()
canvas.save()
reader = PdfReader('tools-report.pdf')
assert len(reader.pages) == 1 and 'Result 42' in reader.pages[0].extract_text()
", L.T("已用 ReportLab 生成 PDF，并用 pypdf 提取文字。", "Created a ReportLab PDF and extracted its text with pypdf."));
        Poppler(c);

        Script(c, "image", L.T("Pillow 图像处理", "Pillow image processing"), Python, @"
from PIL import Image
image = Image.new('RGB', (3, 2), (0, 0, 0))
image.putpixel((0, 0), (9, 66, 120))
image.transpose(Image.Transpose.ROTATE_90).save('tools-rotated.png')
with Image.open('tools-rotated.png') as saved:
    assert saved.size == (2, 3) and saved.getpixel((0, 2)) == (9, 66, 120)
", L.T("已旋转并重新打开 PNG，像素位置和颜色正确。", "Rotated a PNG and verified pixel position and color after reopening."));

        Script(c, "sharp", L.T("Sharp 原生图像模块", "Sharp native imaging"), Node, @"
const sharp = require(resolvePackage('sharp'));
const colors = Buffer.from([255, 0, 0, 0, 255, 0]);
await sharp(colors, {raw: {width: 2, height: 1, channels: 3}}).flop().png().toFile('tools-flipped.png');
const pixels = await sharp('tools-flipped.png').raw().toBuffer();
assert.deepEqual([...pixels], [0, 255, 0, 255, 0, 0]);
", L.T("已镜像 PNG 并核对像素顺序。", "Flipped a PNG and checked the pixel order."));

        Script(c, "graphviz", L.T("Graphviz 图表绘制", "Graphviz diagrams"), Node, @"
const viz = await require(resolvePackage('@viz-js/viz')).instance();
const svg = viz.renderString('digraph { alpha -> beta }', {format: 'svg'});
fs.writeFileSync('tools-graph.svg', svg);
const saved = fs.readFileSync('tools-graph.svg', 'utf8');
assert.equal((saved.match(/class=""node""/g) || []).length, 2);
assert.ok(saved.includes('class=""edge""') && saved.includes('<path'));
", L.T("已生成 SVG 并核对两个节点和连线。", "Generated an SVG with two nodes and a connecting edge."));
    }
}
