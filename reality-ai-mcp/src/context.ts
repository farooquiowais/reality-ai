import { randomUUID } from 'node:crypto';
import { readFile, rm } from 'node:fs/promises';
import { join } from 'node:path';
import { encode } from 'gpt-tokenizer/encoding/o200k_base';
import { ErrorCode, McpError } from '@modelcontextprotocol/sdk/types.js';
import { z } from 'zod';

type Block = { id: string; plain_text: string; comments: unknown[]; location: {
  part: string; level?: number; sectionIndex: number;
  cells: { table: number; row: number; cellIndex: number }[];
} };
type Paths = { original_file_path: string; bookmarked_docx_path: string; sidecar_path: string };
const budget = z.number().int().positive().optional().describe('Available document tokens after reserving history, tools, response and client limits. Estimated with o200k_base.');
const ref = z.string().regex(/^P[1-9]\d*$/);
export const open = z.strictObject({ filePath: z.string().min(1), mode: z.enum(['auto','full','outline']).optional(), token_budget: budget });
export const close = z.strictObject({ document_id: z.string() });
export const read = close.extend({
  mode: z.enum(['auto','full','outline','page','search','section','paragraphs','table','references','comments','stats']),
  token_budget: budget, cursor: z.number().int().nonnegative().optional(),
  queries: z.array(z.string().trim().min(1)).min(1).max(32).optional(),
  neighbors: z.number().int().min(0).max(20).optional(), refs: z.array(ref).min(1).optional(),
  section: z.string().optional(), part: z.string().optional(), table: z.number().int().positive().optional(),
  rows: z.array(z.number().int().positive()).optional(), cells: z.array(z.number().int().positive()).optional(),
});
function invalid(message: string): never { throw new McpError(ErrorCode.InvalidParams, message); }
const count = (value: string) => encode(value, { disallowedSpecial: new Set() }).length;
const normalize = (s: string) => s.normalize('NFC').toLowerCase();
const sessions = new Map<string, Review>();
export function session(id: string) { return sessions.get(id) ?? invalid('Unknown or closed document. Open it again.'); }

class Review {
  readonly id = randomUUID();
  readonly lines: string[];
  readonly sections: string[];
  readonly tokens: number;
  readonly delivered = new Set<number>();
  readonly searchable: string[];
  constructor(readonly dir: string, readonly paths: Paths, readonly blocks: Block[]) {
    this.sections = blocks.map(({location:l}) => `${l.part}:${l.sectionIndex}`);
    this.searchable = blocks.map(b => normalize(b.plain_text));
    this.lines = blocks.map((b,i) => {
      const l = b.location;
      const place = l.cells.map(c => `T${c.table}R${c.row}C${c.cellIndex}`).join('/');
      const notes = b.comments.length ? ` comments=${JSON.stringify(b.comments)}` : '';
      return `[P${i+1}${place ? ' '+place : ''}] ${'#'.repeat(l.level ?? 0)}${l.level ? ' ' : ''}${b.plain_text}${notes}`;
    });
    this.tokens = count(this.render(blocks.map((_,i) => i)));
  }
  index(key: string) {
    const i = Number(key.slice(1))-1;
    if (!ref.safeParse(key).success || !this.blocks[i]) invalid('Unknown paragraph reference.');
    return i;
  }
  resolve(key: string) {
    const i = this.index(key);
    if (!this.delivered.has(i)) invalid('Read the paragraph before editing it.');
    return this.blocks[i].id;
  }
  render(indices: number[]) {
    return indices.map((i,k) => (this.sections[i] !== this.sections[indices[k-1]] ? `@${this.sections[i]}\n` : '') + this.lines[i]).join('\n');
  }
  select(q: z.infer<typeof read>) {
    const all = this.blocks.map((_,i) => i);
    switch(q.mode) {
      case 'outline': return all.filter(i => this.blocks[i].location.level || this.sections[i] !== this.sections[i-1]);
      case 'comments': return all.filter(i => this.blocks[i].comments.length);
      case 'section':
        if (!q.section || !this.sections.includes(q.section)) invalid('Supply a section ID from the outline, without @.');
        return all.filter(i => this.sections[i] === q.section);
      case 'table':
        if (!q.part || !q.table) invalid('Specify part and table.');
        return all.filter(i => {
          const l = this.blocks[i].location;
          return l.part === q.part && l.cells.some(c => c.table === q.table && (!q.rows || q.rows.includes(c.row)) && (!q.cells || q.cells.includes(c.cellIndex)));
        });
      case 'paragraphs': case 'search': case 'references': {
        let hits: number[];
        if(q.mode === 'paragraphs') hits = (q.refs ?? invalid('Supply refs.')).map(r => this.index(r));
        else {
          const terms = new Set(q.queries?.map(normalize));
          if(q.mode === 'references') {
            for (const r of q.refs ?? invalid('Supply refs.')) {
              const text = this.searchable[this.index(r)];
              for(const m of text.matchAll(/\b(?:section|clause|article|schedule)\s+(\d+(?:\.\d+)*)\b|"([^"\n]{1,100})"/gu)) terms.add(m[2] ?? m[0]);
            }
          }
          if (!terms.size && q.mode === 'search') invalid('Supply queries.');
          hits = all.filter(i => [...terms].some(term => this.searchable[i].includes(term)));
        }
        const neighbors = q.neighbors ?? 0;
        const selected = new Set<number>();
        for(const i of hits) for(let j=Math.max(0,i-neighbors);j<=Math.min(i+neighbors,all.length-1);j++) selected.add(j);
        return all.filter(i => selected.has(i));
      }
      case 'stats': return [];
      default: return all;
    }
  }
  query(q: z.infer<typeof read>) {
    const limit = q.token_budget ?? 8000;
    const mode = q.mode === 'auto' ? (this.tokens <= limit ? 'full' : 'page') : q.mode;
    if (mode === 'full' && q.token_budget && this.tokens > limit)
      invalid(`Full context needs ${this.tokens} document tokens. Use page or increase token_budget.`);
    const indices = this.select({...q,mode});
    const start = q.cursor ?? 0;
    if (start > indices.length || (start && mode === 'full')) invalid('Invalid cursor.');
    let end = indices.length;
    if (mode !== 'full') {
      let used = 0;
      end = start;
      while (end < indices.length) {
        const i = indices[end];
        used += count((end === start || this.sections[i] !== this.sections[indices[end-1]] ? `@${this.sections[i]}\n` : '') + this.lines[i] + '\n');
        if (used > limit && end > start) break;
        end++;
      }
    }
    const chunk = indices.slice(start,end);
    const text = this.render(chunk);
    const tokens = count(text);
    if(mode !== 'full' && tokens > limit) invalid(`Increase token_budget to at least ${tokens} for this block.`);
    for(const i of chunk) this.delivered.add(i);
    const missing = this.blocks.findIndex((_,i) => !this.delivered.has(i));
    return { document_id:this.id, mode, full_tokens:this.tokens, content_tokens:tokens, content:text,
      total:this.blocks.length, matched:indices.length, returned:chunk.length, next_cursor:end < indices.length ? end : null,
      delivered:this.delivered.size, first_unread_cursor:missing < 0 ? null : missing };
  }
}

export async function openReview(dir:string, paths:Paths, q:z.infer<typeof open>) {
  const review = new Review(dir,paths,JSON.parse(await readFile(join(dir,'review.planned_context.json'),'utf8')));
  const result = review.query({document_id:review.id, mode:q.mode ?? 'auto', token_budget:q.token_budget});
  sessions.set(review.id,review);
  return result;
}
export async function closeReview(id:string) {
  const review = session(id);
  await rm(review.dir,{recursive:true,force:true});
  sessions.delete(id);
  return {closed:true};
}
