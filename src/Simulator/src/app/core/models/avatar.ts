/**
 * Generated employee photos: simple illustrated portraits drawn as SVG, so the simulator ships
 * with "pre-added" photos without using real people's images. Same seed → same avatar.
 */

const SKIN = ['#f5d0b5', '#e8b996', '#d4a07a', '#b97f57', '#8d5a3b', '#6b4026'];
const HAIR = ['#1f1a17', '#3b2a20', '#5a3a22', '#8a5a2b', '#b8862f', '#2d2d2d', '#6e6e6e'];
const SHIRT = ['#4680ff', '#1de9b6', '#ffb64d', '#ff5370', '#7c4dff', '#00bcd4', '#37474f', '#8bc34a'];
const BG = ['#e3f2fd', '#e8f5e9', '#fff3e0', '#fce4ec', '#ede7f6', '#e0f7fa', '#f3f4f6'];
const SCARF = ['#37474f', '#6d4c41', '#3949ab', '#00897b', '#8e24aa', '#c62828'];

/** Small deterministic PRNG so an avatar can be rebuilt from its seed. */
function rng(seed: string): () => number {
  let h = 2166136261;
  for (let i = 0; i < seed.length; i++) h = Math.imul(h ^ seed.charCodeAt(i), 16777619);
  return () => {
    h = Math.imul(h ^ (h >>> 15), 2246822507);
    h = Math.imul(h ^ (h >>> 13), 3266489909);
    return ((h ^= h >>> 16) >>> 0) / 4294967296;
  };
}

const pick = <T>(r: () => number, list: T[]): T => list[Math.floor(r() * list.length)];

/** Returns an SVG portrait as a data URL. */
export function generateAvatar(seed: string): string {
  const r = rng(seed);
  const skin = pick(r, SKIN);
  const hair = pick(r, HAIR);
  const shirt = pick(r, SHIRT);
  const bg = pick(r, BG);
  const style = Math.floor(r() * 5); // 0 short, 1 side part, 2 long, 3 headscarf, 4 bald + beard
  const beard = style === 4 || (style < 2 && r() < 0.35);
  const glasses = r() < 0.2;

  const hairBack =
    style === 2 ? `<path d="M52 92 Q48 40 100 36 Q152 40 148 92 L150 150 L50 150 Z" fill="${hair}"/>` : '';
  const scarf =
    style === 3
      ? `<path d="M50 104 Q46 40 100 34 Q154 40 150 104 L156 170 L44 170 Z" fill="${pick(r, SCARF)}"/>`
      : '';
  const hairTop =
    style === 0
      ? `<path d="M64 82 Q64 46 100 44 Q136 46 136 82 Q124 64 100 64 Q76 64 64 82 Z" fill="${hair}"/>`
      : style === 1
        ? `<path d="M62 86 Q60 44 104 44 Q140 48 138 84 Q130 60 96 62 Q78 66 62 86 Z" fill="${hair}"/>`
        : style === 2
          ? `<path d="M62 90 Q60 44 100 42 Q140 44 138 90 Q130 62 100 60 Q70 62 62 90 Z" fill="${hair}"/>`
          : '';
  const beardSvg = beard ? `<path d="M72 104 Q74 138 100 142 Q126 138 128 104 Q118 124 100 124 Q82 124 72 104 Z" fill="${hair}" opacity="0.9"/>` : '';
  const glassesSvg = glasses
    ? `<g fill="none" stroke="#263238" stroke-width="2.5"><circle cx="86" cy="92" r="9"/><circle cx="114" cy="92" r="9"/><path d="M95 92 H105"/></g>`
    : '';

  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 200">
<rect width="200" height="200" fill="${bg}"/>
${hairBack}${scarf}
<path d="M40 200 Q42 150 100 146 Q158 150 160 200 Z" fill="${shirt}"/>
<rect x="88" y="120" width="24" height="30" rx="8" fill="${skin}"/>
<ellipse cx="100" cy="94" rx="36" ry="42" fill="${skin}"/>
${hairTop}
<circle cx="86" cy="92" r="4" fill="#263238"/><circle cx="114" cy="92" r="4" fill="#263238"/>
<path d="M88 114 Q100 122 112 114" stroke="#7b3f2a" stroke-width="3" fill="none" stroke-linecap="round"/>
${beardSvg}${glassesSvg}
</svg>`;
  return 'data:image/svg+xml;utf8,' + encodeURIComponent(svg.replace(/\n/g, ''));
}

/**
 * Turn any image (SVG data URL, upload, webcam frame) into a small JPEG data URL,
 * the format a terminal uploads as an attendance photo.
 */
export function toJpeg(src: string, size = 240, quality = 0.8): Promise<string> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => {
      const canvas = document.createElement('canvas');
      canvas.width = size;
      canvas.height = size;
      const ctx = canvas.getContext('2d');
      if (!ctx) return reject(new Error('Canvas not available'));
      // cover-crop to a square
      const s = Math.min(img.naturalWidth || size, img.naturalHeight || size);
      const sx = ((img.naturalWidth || size) - s) / 2;
      // Portraits: keep more of the top, where the face usually is.
      const sy = ((img.naturalHeight || size) - s) * 0.3;
      ctx.drawImage(img, sx, sy, s, s, 0, 0, size, size);
      resolve(canvas.toDataURL('image/jpeg', quality));
    };
    img.onerror = () => reject(new Error('Could not read the image'));
    img.src = src;
  });
}
