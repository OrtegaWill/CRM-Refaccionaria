// IT-898: «Por seguir» llega después de la barra de subsecciones; el guion la busca con sondeo, no con una sola lectura.
import { describe, expect, it } from 'vitest';
import { buscarSubseccion } from './navegador/subseccion.mjs';

/** Un `p` de Playwright de mentira: la pestaña aparece en la lectura número `llegaEn`; «Más» existe y está vacío. */
function pagina({ llegaEn = Infinity, enMas = false } = {}) {
  let lecturas = 0;
  let reloj = 0;
  const loc = (sel) => ({
    first: () => ({
      sel,
      count: async () => 1,
      getAttribute: async () => 'true',
      click: async () => {},
    }),
    waitFor: async () => {},
    count: async () => {
      if (sel.startsWith('nav.subsecciones')) return ++lecturas >= llegaEn ? 1 : 0;
      if (sel === '[data-menu-mas] a') return enMas ? 1 : 0;
      return 1;
    },
  });
  return {
    p: { locator: (sel) => loc(sel), waitForTimeout: async (ms) => void (reloj += ms) },
    ahora: () => reloj,
    lecturas: () => lecturas,
  };
}

describe('buscarSubseccion (IT-898)', () => {
  it('si la pestaña aparece en la tercera lectura, la encuentra como pestaña', async () => {
    const m = pagina({ llegaEn: 3 });
    const r = await buscarSubseccion(m.p, 'Por seguir', { ahora: m.ahora });
    expect(r.sel).toContain('nav.subsecciones');
    expect(m.lecturas()).toBe(3);
  });

  it('si está en «Más opciones», la toma de ahí', async () => {
    const m = pagina({ enMas: true });
    const r = await buscarSubseccion(m.p, 'Por seguir', { ahora: m.ahora });
    expect(r.sel).toBe('[data-menu-mas] a');
  });

  it('si nunca aparece, falla al tope con un mensaje claro', async () => {
    const m = pagina();
    await expect(
      buscarSubseccion(m.p, 'Por seguir', { tope: 1000, pausa: 250, ahora: m.ahora }),
    ).rejects.toThrow('«Por seguir» no apareció en 1000 ms ni como pestaña ni en «Más opciones»');
  });
});
