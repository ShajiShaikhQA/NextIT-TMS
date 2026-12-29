/**
 * English / Arabic texts for the simulator.
 *
 * The texts are kept in two files you can edit with any text editor:
 *   src/Simulator/src/assets/i18n/en.json   (English wording, optional overrides)
 *   src/Simulator/src/assets/i18n/ar.json   (Arabic, shown right-to-left)
 * Each line is  "English text": "translation". A text missing from the file is shown in English.
 * {name} in a text is filled in by the code (for example "{count} devices").
 * After editing, reload the browser (ng serve picks the file up straight away).
 */
export type Lang = 'en' | 'ar';

export const LANGUAGES: { code: Lang; label: string }[] = [
  { code: 'en', label: 'English' },
  { code: 'ar', label: 'العربية' }
];

/** Where the translation files live in the repository, shown in the language menu. */
export const TRANSLATION_FOLDER = 'src/Simulator/src/assets/i18n/';

const STORAGE_KEY = 'nextit.sim.lang';
let dict: Record<string, string> = {};
let lang: Lang = 'en';

export function currentLang(): Lang {
  return lang;
}

export function isRtl(): boolean {
  return lang === 'ar';
}

/** Reads the chosen language and its texts before the app starts. */
export async function loadLanguage(): Promise<void> {
  lang = readSaved() === 'ar' ? 'ar' : 'en';
  document.documentElement.lang = lang;
  document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr';
  try {
    const res = await fetch(`assets/i18n/${lang}.json`, { cache: 'no-cache' });
    if (res.ok) dict = await res.json();
  } catch {
    dict = {};
  }
}

function readSaved(): string | null {
  try {
    return localStorage.getItem(STORAGE_KEY);
  } catch {
    return null;
  }
}

/** Switches the language and reloads the page so every screen and the layout direction change together. */
export function setLanguage(code: Lang): void {
  try {
    localStorage.setItem(STORAGE_KEY, code);
  } catch {
    /* storage blocked: the choice lasts for this page only */
  }
  location.reload();
}

/** The text in the current language. Use {name} placeholders with params. */
export function t(key: string, params?: Record<string, string | number | null | undefined>): string {
  let s = dict[key];
  if (s === undefined || s === '') s = key;
  if (params) for (const [k, v] of Object.entries(params)) s = s.split('{' + k + '}').join(v == null ? '' : String(v));
  return s;
}
