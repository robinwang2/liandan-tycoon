// Reapply these append-only rows after merging a sibling worktree's workbooks.
import ExcelJS from 'exceljs';
import { readFile, writeFile } from 'node:fs/promises';

const copy = [
  ['heading', '本月要事', 'Monthly focus'],
  ['mentor', '老周：这月咱们先{行动}。', "Zhou: Let's start with {行动} this month."],
  ['mentorEmpty', '老周：手头的事都安排好了，可以结束本月了。', "Zhou: You're all set. Time to wrap up the month."],
  ['funding', '业绩系数 {业绩}，现持股 {股权}%，这时谈下一轮能拿到报价。', 'Performance is {业绩} and you hold {股权}%. Investors are ready to make an offer.'],
  ['morale', '团队士气只剩 {士气}，已经拖慢了大家的工作。', 'Team morale is down to {士气}, slowing everyone down.'],
  ['vam', '对赌还剩 {月数} 个月，用户数是 {现在}，目标是 {目标}。', 'You have {月数} months left to reach {目标} users. You currently have {现在}.'],
  ['reg', '监管压力到了 {压力}，越接近 {上限} 越容易触发调查。', 'Regulatory pressure is {压力}. At {上限}, the authorities can intervene.'],
  ['empty', '可以结束本月了', 'Ready to end the month'],
  ['go', '去做', 'Go to action'],
  ['ignore', '忽略', 'Ignore'],
  ['setting', '回合提醒', 'Monthly reminders'],
  ['ask', '接下来还要我每月帮你挑一件要紧事吗？以后也可以在设置里改。', 'Want me to keep picking one thing to tackle each month? You can change this in Settings.'],
  ['keep', '继续提醒', 'Keep reminders'],
  ['off', '关闭提醒', 'Turn reminders off'],
  ['code', '产品体验现在是 {体验}，亲自改一轮产品能提高体验。', 'Product quality is {体验}. A coding session can improve it.'],
  ['cash', '账上还有{现金}，按现在的开支只能撑 {月数} 个月。', 'You have {现金} left, enough for {月数} months at the current burn rate.'],
  ['price', '改为高价订阅', 'Switch to premium pricing'],
  ['pricing', '本月预计亏损{亏损}，提高订阅价格能增加每位付费用户的收入。', 'You are on track to lose {亏损} this month. Premium pricing brings in more per paying user.'],
  ['compute', '增加租用显卡', 'Rent more GPUs'],
  ['project', '推进「{项目}」', 'Work on {项目}'],
  ['hire', '录用{姓名}', 'Hire {姓名}'],
  ['work', '恢复正常工时', 'Restore normal hours'],
  ['selfdev', '现金有{现金}，足够组建自己的模型团队。', 'You have {现金} on hand, enough to fund an in-house model team.'],
  ['wash', '保险柜里还有 {张数} 张黑料，先处理涉嫌违法的记录再上市。', 'There are {张数} files in the vault. Clean up criminal evidence before the IPO.'],
  ['ideo', '新路线已开放，本月还有 {行动点} 个行动点可以投入。', 'The new path is open and you have {行动点} AP to spend this month.'],
];
const params = [
  ['bad', 3, '要紧档；先比较档位，再比较该档分数'],
  ['gold', 2, '机会档'], ['warn', 1, '留意档'],
  ['weight', 100, '一般行动同档分 = 权重 × 紧迫度，紧迫度限制在 0 到 1，同分保留参谋原序'],
  ['cashWeight', 120, '现金风险分 = 权重 × (1 − 续航月数 / advice.cash.runway)'],
  ['boardWeight', 110, '逼宫风险分 = 权重 × (1 − 口碑 / advice.coup.rep)'],
  ['crimeWeight', 110, '经侦风险分 = 权重 × 累计违法曝光 / scandal.probeLine'],
  ['deadlineWeight', 100, '临期项目和对赌分 = 权重 × (1 − 剩余月数 / 各自的提前提醒月数)'],
  ['opportunity', 0.5, '一般机会的紧迫度；可以上市时取满分'],
  ['codeQuality', 90, '体验低于此值且有行动点时建议亲自改产品'],
];
async function append(book, sheetName, rows) {
  const file = new URL('../../tables/' + book + '.xlsx', import.meta.url);
  const workbook = new ExcelJS.Workbook();
  await workbook.xlsx.readFile(file);
  const sheet = workbook.getWorksheet(sheetName);
  const keys = new Set(sheet.getColumn(1).values);
  let changed = false;
  for (const row of rows) {
    if (keys.has(row[0])) continue;
    const previous = sheet.lastRow, added = sheet.addRow(row);
    added.height = previous.height;
    added.eachCell((cell, index) => { cell.style = previous.getCell(index).style; });
    changed = true;
  }
  if (changed) await workbook.xlsx.writeFile(file);
}
await append('文本', '参谋', copy.map(([key, zh]) => ['focus.' + key, zh]));
await append('平衡参数', '参数', params.map(([key, value, desc]) => ['focus.' + key, value, null, null, null, desc, '本月要事']));
const file = new URL('../../src/i18n/en/text.json', import.meta.url);
const translations = JSON.parse(await readFile(file, 'utf8'));
for (const [, zh, en] of copy) translations[zh] ??= en;
await writeFile(file, JSON.stringify(translations, null, 1) + '\n');
