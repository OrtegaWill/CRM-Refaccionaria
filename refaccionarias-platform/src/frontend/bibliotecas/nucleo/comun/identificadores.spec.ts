import { esUuidV7, uuidV7 } from './identificadores';

describe('Identificadores de la terminal (IT-033; SPEC-VEN-001 §6.1, T1)', () => {
  it('son UUID versión 7: versión 7, variante 10 y los 48 bits de la hora al inicio', () => {
    const t = Date.UTC(2026, 11, 2, 15, 30, 0);
    const u = uuidV7(t);
    expect(esUuidV7(u)).toBe(true);
    expect(u.slice(0, 8) + u.slice(9, 13)).toBe(t.toString(16).padStart(12, '0'));
  });

  it('no se repiten y se ordenan por la hora', () => {
    const a = uuidV7(1_000_000_000_000);
    const b = uuidV7(1_000_000_000_001);
    expect(a).not.toBe(uuidV7(1_000_000_000_000));
    expect(a < b).toBe(true);
  });

  it('esUuidV7 rechaza otras versiones y textos que no son un identificador', () => {
    expect(esUuidV7('123e4567-e89b-42d3-a456-426614174000')).toBe(false);
    expect(esUuidV7('no-es-un-uuid')).toBe(false);
  });
});
