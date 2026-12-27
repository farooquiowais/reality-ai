import { contract, connect, nodes, openDoc, root, text } from '../test-harness/documents.mjs';
import { mkdtemp, rm, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { pathToFileURL } from 'node:url';
import { execFileSync } from 'node:child_process';
import assert from 'node:assert/strict';

const dir = await mkdtemp(join(tmpdir(), 'redline-'));
const m = await connect(dir);
try {
  const file = join(dir,'terms.docx');
  await contract(file, 2, true);
  const read = await m.read(file);
  const ids = [...read.markdown_content.matchAll(/\[\[(BMK_P_\w+)\]\]\s*<!-- CONTEXT: null -->\s*Net 30 days/g)];
  assert.equal(ids.length, 2);
  const result = await m.edit(read,[{Id:ids[1][1],Type:'REWRITE_PARAGRAPH',NewText:'Net 45 days',Comment:'Allow 15 extra days for invoice approval in Schedule 2.'}]);
  assert.equal(result.applied,1);
  const doc = await openDoc(result.final_docx_path);
  const escape = s => s.replaceAll('&','&amp;').replaceAll('<','&lt;');
  const rows = nodes(doc('document'),'tbl').map((table,i)=>{
    const p = nodes(table,'p')[0];
    const value = Array.from(p.childNodes).map(n=>{
      if(n.localName==='del') return `<del>${escape(n.textContent)}</del>`;
      if(n.localName==='ins') return `<ins>${escape(text(n))}</ins>`;
      return n.localName==='r'?escape(text(n)):'';
    }).join('');
    return `<tr><td>Schedule ${i+1}</td><td>${value}</td></tr>`;
  }).join('');
  const comment = text(nodes(doc('comments'),'comment').at(-1));
  const page = join(dir,'preview.html');
  await writeFile(page,`<!doctype html><meta charset=utf-8><style>
  body{background:#eef2f7;color:#182e49;font:22px sans-serif;margin:0}main{width:650px;background:white;padding:38px 48px;height:340px}small{font:bold 15px sans-serif;letter-spacing:2px;color:#486487}h1{font: bold 34px Georgia,serif;margin:18px 0 26px}table{width:100%;border-collapse:collapse}td,th{border:1px solid #c3cfdd;padding:17px;text-align:left}th{background:#ecf2fa;font-size:18px}del{color:#b62035;background:#ffe5ea}ins{margin-left:5px;color:#0752aa;background:#dfeeff}tr:last-child td:last-child{border-right:4px solid #2466c3}aside{position:absolute;top:174px;left:770px;width:250px;padding:20px;border-radius:10px;border-left:4px solid #2466c3;background:white;font:19px/1.4 sans-serif}b{display:block;color:#19579f;margin-bottom:10px}</style>
  <main><small>CONTRACT REVIEW &nbsp; / &nbsp; SAMPLE</small><h1>Payment terms</h1><table><tr><th>Schedule</th><th>Payment deadline</th></tr>${rows}</table></main><aside><b>Reality AI</b>${escape(comment)}</aside>`);
  execFileSync('firefox',['--headless','--no-remote','--profile',dir,'--window-size','1100,350','--screenshot',join(root,'docs','redline.png'),pathToFileURL(page).href],{timeout:30000});
} finally { await m.client.close(); await rm(dir,{recursive:true,force:true}); }
