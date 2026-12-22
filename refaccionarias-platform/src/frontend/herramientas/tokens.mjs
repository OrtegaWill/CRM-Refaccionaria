import { readFileSync } from 'node:fs';

export const RUTA_TOKENS = new URL('../bibliotecas/ui/tokens/tokens.css', import.meta.url);

/**
 * Lee tokens.css y devuelve los colores de cada tema: { claro: {nombre: '#RRGGBB'}, oscuro: {...} }.
 * Solo se toman valores hexadecimales; rgba (focus-soft, sombras) no es color de texto.
 */
export function leerTokens(css = readFileSync(RUTA_TOKENS, 'utf8')) {
  const sinComentarios = css.replace(/\/\*[\s\S]*?\*\//g, '');
  const temas = {};
  for (const [clase, nombre] of [
    ['theme-light', 'claro'],
    ['theme-dark', 'oscuro'],
  ]) {
    const bloque = new RegExp(`\\.${clase}\\s*\\{([\\s\\S]*?)\\n\\}`).exec(sinComentarios);
    if (!bloque) throw new Error(`No se encontró el bloque .${clase} en tokens.css`);
    const colores = {};
    for (const m of bloque[1].matchAll(/--([a-z0-9-]+):\s*(#[0-9a-fA-F]{6})\s*;/g)) {
      colores[m[1]] = m[2].toUpperCase();
    }
    temas[nombre] = colores;
  }
  return temas;
}

function canal(c) {
  const v = c / 255;
  return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
}

export function luminancia(hex) {
  const n = parseInt(hex.slice(1), 16);
  return 0.2126 * canal((n >> 16) & 255) + 0.7152 * canal((n >> 8) & 255) + 0.0722 * canal(n & 255);
}

/** Relación de contraste de WCAG 2.x. */
export function contraste(a, b) {
  const [x, y] = [luminancia(a), luminancia(b)].sort((p, q) => q - p);
  return (x + 0.05) / (y + 0.05);
}

/**
 * Pares de texto sobre fondo que usa el Design System (diseno-interfaz.md §3.1). Cada uno debe
 * superar 4.5:1 en los dos modos. Si se agrega un uso de color de texto, se agrega aquí.
 */
export const PARES_TEXTO = [
  ['text', 'surface'],
  ['text', 'bg'],
  ['text', 'surface-2'],
  ['text', 'surface-3'],
  ['text-2', 'surface'],
  ['text-2', 'bg'],
  ['text-2', 'surface-2'],
  ['text-3', 'surface'],
  ['text-3', 'bg'],
  ['text-3', 'surface-2'],
  ['primary-text', 'primary-soft'],
  ['ok', 'ok-soft'],
  ['warn', 'warn-soft'],
  ['danger', 'danger-soft'],
  ['ok', 'surface'],
  ['warn', 'surface'],
  ['danger', 'surface'],
  ['primary-text', 'surface'],
  ['info', 'info-soft'],
  ['info', 'surface'],
];

/** Texto sobre el color de acción (botón primario, en reposo y en hover). */
export const PARES_SOBRE_PRIMARIO = [['on-primary', 'primary']];

/**
 * Texto grande (24 px en negrita) sobre el botón Cobrar, con el naranja del prototipo (diseño 2026-12, elegido el 22 dic).
 * El texto grande pide 3:1 (WCAG 1.4.3); por eso la pantalla le da la letra de --text-title.
 */
export const PARES_TEXTO_GRANDE = [
  ['on-primary', 'cobrar'],
  ['on-primary', 'cobrar-hover'],
];

/** Texto sobre el fondo del hover del botón primario (SC-005, opción B). */
export const PARES_HOVER = [['on-primary', 'primary-hover']];
