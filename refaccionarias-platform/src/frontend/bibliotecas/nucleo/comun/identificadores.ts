/**
 * Identificadores que genera la terminal (IT-033; SPEC-VEN-001 §6.1, T1): `documentoId`, `lineaId`, `pagoId`,
 * `movimientoId`, `arqueoId` y `corteId` son UUID versión 7 (ADR-004). Se conservan en el diario local **antes** de
 * enviar: ligan una autorización a algo que aún no existe, impiden duplicados aunque cambie la clave de idempotencia y
 * permiten recuperar el resultado si se perdió la respuesta.
 */

const HEX = '0123456789abcdef';

function aleatorios(n: number): Uint8Array {
  const bytes = new Uint8Array(n);
  const c = globalThis.crypto;
  if (c?.getRandomValues) c.getRandomValues(bytes);
  else for (let i = 0; i < n; i++) bytes[i] = Math.floor(Math.random() * 256);
  return bytes;
}

/** Un UUID versión 7: 48 bits de milisegundos, versión 7, variante 10 y el resto al azar. */
export function uuidV7(ahora: number = Date.now()): string {
  const b = aleatorios(16);
  let t = ahora;
  for (let i = 5; i >= 0; i--) {
    b[i] = t % 256;
    t = Math.floor(t / 256);
  }
  b[6] = (b[6] & 0x0f) | 0x70;
  b[8] = (b[8] & 0x3f) | 0x80;
  let s = '';
  for (let i = 0; i < 16; i++) {
    s += HEX[b[i] >> 4] + HEX[b[i] & 15];
    if (i === 3 || i === 5 || i === 7 || i === 9) s += '-';
  }
  return s;
}

export const esUuidV7 = (t: string): boolean =>
  /^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/.test(t);
