// 网页单文件试玩版的发布后处理：把内联脚本（代码 + 所有文案/数值表）
// 压缩 + 异或加密 + base64 打包进一个自解密加载器，
// 这样文案和数值表都搜不到明文，体积比原包更小，仍是双击即开的单个 html。
//
// 用法：
//   node tools/obfuscate.mjs [输入html] [输出html]
// 默认：dist/index.html → web-obfuscated/大模型大亨-混淆版.html
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import JO from 'javascript-obfuscator';

const inFile = process.argv[2] || 'dist/index.html';
const outFile = process.argv[3] || 'web-obfuscated/大模型大亨-混淆版.html';

const html = fs.readFileSync(inFile, 'utf8');

// 1) 取出唯一的内联 module 脚本（vite 单文件打包，代码和数据都在里面）
const openTag = '<script type="module" crossorigin>';
const open = html.indexOf(openTag);
if (open < 0) throw new Error('找不到内联 module 脚本，确认先跑了 npm run build');
const bodyStart = open + openTag.length;
const bodyEnd = html.indexOf('</script>', bodyStart);
const payloadJs = html.slice(bodyStart, bodyEnd);
const before = html.slice(0, open);           // <head> 等，脚本之前
const after = html.slice(bodyEnd + '</script>'.length); // CSS 等，脚本之后

// 2) 确定性密钥流：用种子驱动的 mulberry32 PRNG，构建端和运行端生成同一串密钥，
//    避免把一大段密钥字面量塞进文件。
const SEED = 0x9e3779b1 ^ (payloadJs.length & 0xffffffff);
const KEYLEN = 2048;
function mulberry32(a) {
  return function () {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
function keystream(seed, len) {
  const r = mulberry32(seed);
  const k = new Uint8Array(len);
  for (let i = 0; i < len; i++) k[i] = (r() * 256) & 255;
  return k;
}

// 3) gzip 压缩 → 异或 → base64
const gz = zlib.gzipSync(Buffer.from(payloadJs, 'utf8'), { level: 9 });
const key = keystream(SEED, KEYLEN);
const enc = Buffer.allocUnsafe(gz.length);
for (let i = 0; i < gz.length; i++) enc[i] = gz[i] ^ key[i % KEYLEN];
const b64 = enc.toString('base64');

// 4) 自解密加载器（浏览器原生 DecompressionStream('gzip')）。
//    base64 负载体量大，单独放一个全局变量，不进混淆器（否则会被当字符串数组而膨胀）；
//    加载器逻辑（含密钥推导、异或、解压）用 javascript-obfuscator 强混淆，藏住解包手法。
const payloadDecl = `window.__P=${JSON.stringify(b64)};`;
const loaderSrc = `
(async () => {
  const P = window.__P; delete window.__P;
  const SEED = ${SEED} | 0;
  const KEYLEN = ${KEYLEN};
  function rng(a) {
    return function () {
      a |= 0; a = (a + 0x6d2b79f5) | 0;
      let t = Math.imul(a ^ (a >>> 15), 1 | a);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }
  const r = rng(SEED);
  const K = new Uint8Array(KEYLEN);
  for (let i = 0; i < KEYLEN; i++) K[i] = (r() * 256) & 255;
  const bin = atob(P);
  const n = bin.length;
  const raw = new Uint8Array(n);
  for (let i = 0; i < n; i++) raw[i] = bin.charCodeAt(i) ^ K[i % KEYLEN];
  const ds = new DecompressionStream('gzip');
  const txt = await new Response(new Blob([raw]).stream().pipeThrough(ds)).text();
  const url = URL.createObjectURL(new Blob([txt], { type: 'text/javascript' }));
  await import(url);
})();
`;

const loaderObf2 = JO.obfuscate(loaderSrc, {
  compact: true,
  controlFlowFlattening: true,
  controlFlowFlatteningThreshold: 0.75,
  deadCodeInjection: false,
  stringArray: true,
  stringArrayThreshold: 1,
  stringArrayEncoding: ['rc4'],
  numbersToExpressions: true,
  simplify: true,
  selfDefending: true,
  identifierNamesGenerator: 'mangled',
  target: 'browser',
}).getObfuscatedCode();

const newScript =
  `<script>${payloadDecl}</script>\n` +
  `<script type="module">${loaderObf2}</script>`;

const outHtml = before + newScript + after;
fs.mkdirSync(path.dirname(outFile), { recursive: true });
fs.writeFileSync(outFile, outHtml);

const kb = (n) => (n / 1024).toFixed(0);
console.log(`输入脚本 ${kb(Buffer.byteLength(payloadJs))} KB`);
console.log(`gzip ${kb(gz.length)} KB → base64 ${kb(b64.length)} KB`);
console.log(`输出 ${outFile}：${kb(Buffer.byteLength(outHtml))} KB（原始单文件约 ${kb(Buffer.byteLength(html))} KB）`);
