import sharp from 'sharp';
import { join } from 'node:path';

export const auditPages = ['title', 'settings-game', 'settings-graphics', 'settings-audio', ...[1, 2, 3, 4, 5].map(i => 'wizard-' + i),
  'event', 'action-feedback', 'main', 'monthly-focus', ...['board', 'diplomacy', 'chain', 'team', 'safe', 'perks', 'fin', 'log'].map(id => 'side-' + id),
  'diplomacy', 'diplomacy-llm', 'candidates', 'financing', 'negotiation', 'report', 'slots', 'tutorial-focus', 'ending'];

export async function writeOverview(folder, output, size, lang) {
  const width = 640, height = 360, caption = 32, columns = 4;
  const tiles = [];
  for (const [index, page] of auditPages.entries()) {
    const left = index % columns * width, top = Math.floor(index / columns) * (height + caption);
    const thumb = await sharp(join(folder, page + '.png')).resize(width, height).png().toBuffer();
    const label = Buffer.from(`<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${caption}">
      <text x="8" y="23" font-family="sans-serif" font-size="18" fill="#ecf0f4">${page} · ${size} · ${lang}</text></svg>`);
    tiles.push({ input: label, left, top }, { input: thumb, left, top: top + caption });
  }
  await sharp({ create: { width: columns * width, height: Math.ceil(auditPages.length / columns) * (height + caption),
    channels: 3, background: '#161b26' } }).composite(tiles).png().toFile(output);
}
