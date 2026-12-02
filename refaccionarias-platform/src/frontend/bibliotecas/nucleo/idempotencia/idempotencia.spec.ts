import { describe, expect, it } from 'vitest';
import {
  CODIGO_CUERPO_DISTINTO,
  IntentoLogico,
  LARGO_MAXIMO_DE_CLAVE,
  claveNueva,
} from './idempotencia';

const ok = { ok: true } as const;
const falla = (clase: string, codigo?: string) => ({ ok: false, error: { clase, codigo } });

describe('Idempotencia en el cliente (IT-020, criterio 4; SPEC-CORE-002 §6.3, regla dura 11)', () => {
  it('la clave tiene de 1 a 64 caracteres y cada una es distinta', () => {
    const a = claveNueva();
    expect(a.length).toBeGreaterThan(0);
    expect(a.length).toBeLessThanOrEqual(LARGO_MAXIMO_DE_CLAVE);
    expect(claveNueva()).not.toBe(a);
  });

  it('el reintento con el mismo cuerpo usa la misma clave', () => {
    const i = new IntentoLogico();
    expect(i.clavePara({ a: 1 })).toBe(i.clavePara({ a: 1 }));
  });

  it('otro cuerpo, o una operación nueva tras terminar, usa una clave nueva', () => {
    const i = new IntentoLogico();
    const k = i.clavePara({ a: 1 });
    expect(i.clavePara({ a: 2 })).not.toBe(k);
    const k2 = i.clavePara({ a: 2 });
    i.terminar();
    expect(i.clavePara({ a: 2 })).not.toBe(k2);
  });

  it('un corte de red conserva la clave; un éxito o un rechazo definitivo la sueltan', async () => {
    const i = new IntentoLogico();
    const usadas: string[] = [];
    await i.ejecutar({ a: 1 }, async (k) => (usadas.push(k), falla('sin-red')));
    await i.ejecutar({ a: 1 }, async (k) => (usadas.push(k), falla('servidor')));
    await i.ejecutar({ a: 1 }, async (k) => (usadas.push(k), ok));
    await i.ejecutar({ a: 1 }, async (k) => (usadas.push(k), falla('regla')));
    await i.ejecutar({ a: 1 }, async (k) => (usadas.push(k), ok));
    expect(usadas[1]).toBe(usadas[0]);
    expect(usadas[2]).toBe(usadas[0]);
    expect(usadas[3]).not.toBe(usadas[0]);
    expect(usadas[4]).not.toBe(usadas[3]);
  });

  it('409 en_proceso: el envío original sigue corriendo; la clave se conserva (no es definitivo)', async () => {
    const intento = new IntentoLogico();
    const cuerpo = { a: 1 };
    const r = await intento.ejecutar(cuerpo, async () => ({
      ok: false,
      error: { clase: 'conflicto', codigo: 'core.idempotencia.en_proceso' },
    }));
    expect(r.ok).toBe(false);
    expect(intento.vigente).not.toBeNull();
    const k = intento.vigente;
    await intento.ejecutar(cuerpo, async (clave) => ({ ok: clave === k }));
    expect(intento.vigente).toBeNull();
  });

  it('422 cuerpo_distinto: descarta la clave y reenvía una sola vez con otra', async () => {
    const i = new IntentoLogico();
    const usadas: string[] = [];
    const r = await i.ejecutar({ a: 1 }, async (k) => {
      usadas.push(k);
      return usadas.length === 1 ? falla('regla', CODIGO_CUERPO_DISTINTO) : ok;
    });
    expect(r.ok).toBe(true);
    expect(usadas).toHaveLength(2);
    expect(usadas[1]).not.toBe(usadas[0]);
    // Si vuelve a fallar con lo mismo, no hay un segundo reenvío.
    const j = new IntentoLogico();
    let n = 0;
    const r2 = await j.ejecutar(
      { a: 1 },
      async () => (n++, falla('regla', CODIGO_CUERPO_DISTINTO)),
    );
    expect(r2.ok).toBe(false);
    expect(n).toBe(2);
  });

  it('el intento no conserva el contenido del cuerpo (puede llevar una contraseña)', () => {
    const i = new IntentoLogico();
    i.clavePara({ contrasena: 'secreto-unico-987' });
    expect(JSON.stringify(Object.values(i))).not.toContain('secreto-unico-987');
  });
});
