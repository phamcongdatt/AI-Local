import { AskSource } from './models';

export interface AnswerPart { text: string; cite: AskSource | null; }

/** Một tin nhắn trên màn hình; tin của trợ lý có thể đang được sinh (streaming). */
export interface ChatLine {
  role: 'user' | 'assistant';
  content: string;
  sources: AskSource[];
  cited: number[] | null;
  rewritten: string | null;
  isChat: boolean;
  streaming: boolean;
}

const CITATION = /\[(\d+(?:\s*,\s*\d+)*)\]/g;

export function newLine(role: ChatLine['role'], content: string, streaming: boolean): ChatLine {
  return { role, content, sources: [], cited: null, rewritten: null, isChat: false, streaming };
}

/** Chỉ số `[n]` mà câu trả lời nhắc tới: ưu tiên danh sách server báo, nếu không thì đọc từ nội dung. */
function citedIndexes(m: ChatLine): number[] {
  return m.cited ?? Array.from(m.content.matchAll(CITATION)).flatMap(x => x[1].split(',').map(n => Number(n.trim())));
}

/** Chỉ hiện nguồn câu trả lời thực sự trích dẫn; lời chào, câu "không tìm thấy" thì không kèm nguồn. */
export function citedSources(m: ChatLine): AskSource[] {
  if (m.isChat) return [];
  const cited = citedIndexes(m);
  return m.sources.filter(s => cited.includes(s.index));
}

/** Tách câu trả lời thành đoạn text + chỉ số [n] để biến chỉ số thành liên kết mở tài liệu. */
export function answerParts(m: ChatLine): AnswerPart[] {
  const result: AnswerPart[] = [];
  let last = 0;
  for (const x of m.content.matchAll(/\[(\d+)\]/g)) {
    const source = m.sources.find(s => s.index === Number(x[1])) ?? null;
    if (!source) continue;
    result.push({ text: m.content.slice(last, x.index), cite: source });
    last = x.index + x[0].length;
  }
  result.push({ text: m.content.slice(last), cite: null });
  return result;
}
