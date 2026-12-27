import { readFile, writeFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";
import { join } from "node:path";
import { zipSync, strToU8, unzipSync, strFromU8 } from "fflate";
import { DOMParser } from "@xmldom/xmldom";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport, getDefaultEnvironment } from "@modelcontextprotocol/sdk/client/stdio.js";

export const root = fileURLToPath(new URL("../", import.meta.url));
const w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
const rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
const types = "application/vnd.openxmlformats-officedocument.wordprocessingml";
const namespaces = `xmlns:w="${w}" xmlns:r="${rel}"`;
const paragraph = text => `<w:p><w:r><w:t>${text}</w:t></w:r></w:p>`;
const numbered = `<w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr></w:pPr>`;
const section = `<w:sectPr><w:headerReference w:type="default" r:id="h"/><w:footerReference w:type="default" r:id="f"/></w:sectPr>`;
const shared = "For internal review";
export const clause = "Payment is due within 30 days of invoice.";

function table(text, nested = "") {
  return `<w:tbl><w:tblPr/><w:tblGrid><w:gridCol w:w="3000"/><w:gridCol w:w="3000"/></w:tblGrid>
    <w:tr><w:tc><w:tcPr><w:gridSpan w:val="2"/></w:tcPr>${paragraph(text)}${nested}<w:p/></w:tc></w:tr></w:tbl>`;
}

function page(i) {
  const previous = `<w:p><w:commentRangeStart w:id="${i}"/><w:r><w:t>Review item ${i}</w:t></w:r><w:commentRangeEnd w:id="${i}"/><w:r><w:commentReference w:id="${i}"/></w:r></w:p>
    <w:p><w:ins w:id="${i}" w:author="Fixture"><w:r><w:t>Pending amendment ${i}</w:t></w:r></w:ins></w:p>`;
  const split = i === 0 ? "" : i % 25 === 0 ? `<w:p><w:pPr>${section}</w:pPr></w:p>` : '<w:p><w:r><w:br w:type="page"/></w:r></w:p>';
  return split + paragraph(`Schedule ${i + 1}`) + paragraph(clause) +
    Array.from({ length: 8 }, (_, j) => paragraph(`Provision ${i + 1}.${j + 1}: Written notice must be given before the end of the applicable service period.`)).join("") +
    table(`Fee ${i + 1}`, i === 0 ? table("Nested fee") : "") + previous;
}

const tricky = `<w:p>${numbered}<w:r><w:rPr><w:b/></w:rPr><w:t xml:space="preserve">Notice: </w:t></w:r><w:r><w:rPr><w:i/></w:rPr><w:t>at least 14 days.</w:t></w:r></w:p>
  <w:p><w:r><w:t>Check supplier’s</w:t><w:t xml:space="preserve">  </w:t></w:r><w:r><w:rPr><w:b/></w:rPr><w:t>option</w:t></w:r><w:r><w:t xml:space="preserve"> today.</w:t></w:r></w:p>
  ${paragraph("يجب السداد خلال 30 يوماً أو خلال 30 يوماً.")}
  ${paragraph("Cafe\u0301 — au\u00a0lait.")}`;

// Self-contained OOXML with real part relationships, repeated clauses, page
// boundaries, shared headers, numbering, revisions and an existing comment per page.
export async function contract(file, pages = 2, demo = false) {
  const each = fn => Array.from({ length: pages }, (_, i) => fn(i)).join("");
  const parts = {
    "[Content_Types].xml": `<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
      <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
      ${Object.entries({ document: "document.main", header1: "header", footer1: "footer", comments: "comments", numbering: "numbering" })
        .map(([path, type]) => `<Override PartName="/word/${path}.xml" ContentType="${types}.${type}+xml"/>`).join("")}</Types>`,
    "_rels/.rels": `<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="doc" Type="${rel}/officeDocument" Target="word/document.xml"/></Relationships>`,
    "word/_rels/document.xml.rels": `<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
      <Relationship Id="h" Type="${rel}/header" Target="header1.xml"/><Relationship Id="f" Type="${rel}/footer" Target="footer1.xml"/>
      <Relationship Id="c" Type="${rel}/comments" Target="comments.xml"/><Relationship Id="n" Type="${rel}/numbering" Target="numbering.xml"/></Relationships>`,
    "word/document.xml": `<w:document ${namespaces}><w:body>${each(page)}${tricky}${section}</w:body></w:document>`,
    "word/numbering.xml": `<w:numbering ${namespaces}><w:abstractNum w:abstractNumId="0"><w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="decimal"/><w:lvlText w:val="%1."/></w:lvl></w:abstractNum><w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num></w:numbering>`,
    "word/header1.xml": `<w:hdr ${namespaces}>${paragraph(shared)}${table("Header table")}</w:hdr>`,
    "word/footer1.xml": `<w:ftr ${namespaces}>${paragraph(shared)}${paragraph("Footer note")}</w:ftr>`,
    "word/comments.xml": `<w:comments ${namespaces}>${each(i => `<w:comment w:id="${i}" w:author="Fixture">${paragraph("Existing note")}</w:comment>`)}</w:comments>`,
  };
  if (demo) parts['word/document.xml'] = `<w:document ${namespaces}><w:body>${each(i=>paragraph(`Schedule ${i+1}`)+table('Net 30 days'))}${section}</w:body></w:document>`;
  const entries = Object.fromEntries(Object.entries(parts).map(([key, xml]) => [key, strToU8(xml)]));
  await writeFile(file, zipSync(entries, { mtime: new Date(2020, 0, 1) }), { flag: "wx" });
}

export async function sharedHeaderContract(file) {
  const sharedHeader = `<w:hdr ${namespaces}>${paragraph(shared)}${table("Shared header table")}</w:hdr>`;
  const distinctHeader = `<w:hdr ${namespaces}>${paragraph(shared)}${table("Distinct header table")}</w:hdr>`;
  const ending = id => `<w:p><w:pPr><w:sectPr><w:headerReference w:type="default" r:id="${id}"/><w:footerReference w:type="default" r:id="f"/></w:sectPr></w:pPr></w:p>`;
  const finalSection = id => `<w:sectPr><w:headerReference w:type="default" r:id="${id}"/><w:footerReference w:type="default" r:id="f"/></w:sectPr>`;
  const parts = {
    "[Content_Types].xml": `<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
      <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
      ${Object.entries({ document: "document.main", header1: "header", header2: "header", footer1: "footer" })
        .map(([name,type])=>`<Override PartName="/word/${name}.xml" ContentType="${types}.${type}+xml"/>`).join("")}</Types>`,
    "_rels/.rels": `<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="doc" Type="${rel}/officeDocument" Target="word/document.xml"/></Relationships>`,
    "word/_rels/document.xml.rels": `<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="h1" Type="${rel}/header" Target="header1.xml"/><Relationship Id="h2" Type="${rel}/header" Target="header2.xml"/><Relationship Id="f" Type="${rel}/footer" Target="footer1.xml"/></Relationships>`,
    "word/document.xml": `<w:document ${namespaces}><w:body>${paragraph("Section One")}${paragraph("Shared header text")}${ending("h1")}${paragraph("Section Two")}${paragraph("Shared header text")}${ending("h1")}${paragraph("Section Three")}${paragraph("Shared header text")}${finalSection("h2")}</w:body></w:document>`,
    "word/header1.xml": sharedHeader,
    "word/header2.xml": distinctHeader,
    "word/footer1.xml": `<w:ftr ${namespaces}>${paragraph("Footer")}</w:ftr>`,
  };
  await writeFile(file,zipSync(Object.fromEntries(Object.entries(parts).map(([name,xml])=>[name,strToU8(xml)])),{mtime:new Date(2020,0,1)}),{flag:"wx"});
}

export async function openDoc(file) {
  const archive = unzipSync(await readFile(file));
  return part => new DOMParser().parseFromString(strFromU8(archive[`word/${part}.xml`]), "application/xml");
}
export const nodes = (el, tag) => Array.from(el.getElementsByTagNameNS(w, tag));
export const text = el => nodes(el, "t").map(t => t.textContent).join("");
export const attr = (el, property) => el.getAttributeNS(w, property);
export const paragraphById = (el, id) => nodes(el, "bookmarkStart").find(b => attr(b, "name") === id)?.parentNode;
export const json = async file => JSON.parse(await readFile(file, "utf8"));

export async function connect(dir, entry = join(root, "reality-ai-mcp", "dist", "index.js")) {
  const client = new Client({ name: "reality-ai-evaluation", version: "1" });
  const transport = new StdioClientTransport({ command: process.execPath, args: [entry], cwd: dir,
    env: { ...getDefaultEnvironment(), TMPDIR: dir, TMP: dir, TEMP: dir, DOTNET_NOLOGO: "1" } });
  await client.connect(transport);
  async function call(name, args) {
    const res = await client.callTool({ name, arguments: args }, undefined, { timeout: 300_000 });
    return { isError: res.isError, ...JSON.parse(res.content[0].text) };
  }
  return {
    client,
    read: filePath => call("read_docx_for_analysis", { filePath }),
    edit: (read, operations, dry_run = false) => call("apply_edits_to_docx", {
      ...read.artifacts, original_file_path: read.original_file_path, operations, dry_run,
    }),
  };
}
