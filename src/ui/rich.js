// 表里的数值富文本标记：[好:+10]、[坏:-7]、[中:3 个月]（英文用 [good:..] [bad:..] [neutral:..] 也认）。
// 用方括号是为了不和文案里的 {变量:格式} 占位符冲突。
// 网页在整页 HTML 生成后统一换成着色 span；属性（title 等悬停文字）里只去掉标记、保留文字。
// Unity 端在 GameShell 的 Label 里用同一套规则换成 <color>（unity/Game/Assets/Shell/RichMarks.cs）。语法见 docs/rich-text.md。
const MARK = /\[(好|坏|中|good|bad|neutral):([^[\]]*)\]/g;
const CLASS = { 好: 'good', good: 'good', 坏: 'bad', bad: 'bad', 中: 'neutral', neutral: 'neutral' };
export const plainMarks = s => String(s).replace(MARK, '$2');
export function richMarks(html) {
  if (!html || html.indexOf('[') < 0) return html;
  return html
    .replace(/="([^"]*)"/g, (m, v) => (v.indexOf('[') < 0 ? m : '="' + plainMarks(v) + '"'))
    .replace(MARK, (_, kind, text) => `<span class="rt ${CLASS[kind]}">${text}</span>`);
}
