import type { CSSProperties } from "react";

/** First visible character of a nickname, for avatars. */
export function initial(nickname: string): string {
  return Array.from(nickname.trim())[0]?.toUpperCase() ?? "?";
}

/** Stable hue (0–359) derived from a nickname, so each person keeps one color. */
export function nicknameHue(nickname: string): number {
  let hash = 0;
  for (const character of nickname.trim()) hash = (hash * 31 + (character.codePointAt(0) ?? 0)) % 360;
  return hash;
}

export const hueStyle = (nickname: string) => ({ "--hue": nicknameHue(nickname) }) as CSSProperties;

const nicknameKey = "playkross-nickname";
/** Per-browser convenience: the last nickname used to join or rename. */
export function rememberedNickname(): string {
  try { return localStorage.getItem(nicknameKey) ?? ""; }
  catch { return ""; }
}
export function rememberNickname(nickname: string): void {
  try { if (nickname.trim()) localStorage.setItem(nicknameKey, nickname); }
  catch { /* Storage may be disabled. */ }
}

/** Elapsed time as m:ss, or h:mm:ss after an hour. */
export function formatElapsed(totalSeconds: number): string {
  const seconds = Math.max(0, Math.floor(totalSeconds));
  const pad = (value: number) => String(value).padStart(2, "0");
  const hours = Math.floor(seconds / 3600), minutes = Math.floor(seconds / 60) % 60;
  return hours > 0 ? `${hours}:${pad(minutes)}:${pad(seconds % 60)}` : `${minutes}:${pad(seconds % 60)}`;
}
