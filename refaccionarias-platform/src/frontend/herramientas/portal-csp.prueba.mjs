import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { RAIZ } from './archivos.mjs';

/**
 * IT-646 (SPEC-SYN-003 §8.7): el central sirve el portal con una política de contenido sin scripts en
 * línea. La compilación de producción del portal no debe generar manejadores en línea: con
 * inlineCritical, Angular escribe <link … onload="this.media='all'">, que esa política bloquea. El único
 * guion en línea permitido es el del tema del índice, que el central firma por su hash.
 */
const angular = JSON.parse(readFileSync(`${RAIZ}angular.json`, 'utf8'));
const indice = readFileSync(`${RAIZ}portal/src/index.html`, 'utf8');
const produccion = angular.projects.portal.architect.build.configurations.production;

describe('Portal sin manejadores en línea (SPEC-SYN-003 §8.7, IT-646)', () => {
  it('la compilación de producción del portal desactiva inlineCritical', () => {
    const optimizacion = produccion.optimization;
    expect(typeof optimizacion, 'optimization debe ser un objeto con styles').toBe('object');
    expect(optimizacion.styles?.inlineCritical).toBe(false);
    expect(optimizacion.scripts).toBe(true);
    expect(optimizacion.styles?.minify).toBe(true);
  });

  it('el índice no tiene manejadores de eventos en línea ni guiones de otros dominios', () => {
    expect(indice).not.toMatch(/\son[a-z]+\s*=/i);
    expect(indice).not.toMatch(/<script[^>]*\ssrc\s*=\s*["']?(https?:)?\/\//i);
    expect(indice).not.toMatch(/javascript:/i);
  });

  it('el índice tiene un solo guion en línea, el del tema', () => {
    const guiones = [...indice.matchAll(/<script\b([^>]*)>([\s\S]*?)<\/script\s*>/gi)].filter(
      (m) => !/(^|\s)src\s*=/i.test(m[1]),
    );
    expect(guiones).toHaveLength(1);
    expect(guiones[0][2]).toContain('theme-');
  });
});
