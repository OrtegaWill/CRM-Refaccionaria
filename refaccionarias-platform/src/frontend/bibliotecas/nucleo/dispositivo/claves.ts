/**
 * Par de claves de la PC y firma del desafío (IT-017; SPEC-SYN-001 §5 y §6, ADR-016). Todo con
 * WebCrypto: ECDSA P-256, firma SHA-256 sobre los bytes UTF-8 del texto del desafío, en formato
 * IEEE P1363 (r‖s, el que entrega WebCrypto) y codificada en base64url. La clave privada se genera
 * SIEMPRE con `extractable: false`: nadie, ni este código, puede sacarla del navegador.
 */

export const ALGORITMO_DE_CLAVE: EcKeyGenParams = { name: 'ECDSA', namedCurve: 'P-256' };
export const ALGORITMO_DE_FIRMA: EcdsaParams = { name: 'ECDSA', hash: 'SHA-256' };

/** JWK público que viaja en la activación: solo estos cuatro campos (SPEC-SYN-001 §5). */
export interface ClavePublicaJwk {
  readonly kty: 'EC';
  readonly crv: 'P-256';
  readonly x: string;
  readonly y: string;
}

export function aBase64Url(bytes: ArrayBuffer | Uint8Array): string {
  const arreglo = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes);
  let binario = '';
  for (const b of arreglo) binario += String.fromCharCode(b);
  return btoa(binario).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export function deBase64Url(texto: string): Uint8Array<ArrayBuffer> {
  const base64 = texto.replace(/-/g, '+').replace(/_/g, '/');
  const binario = atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '='));
  const salida = new Uint8Array(binario.length);
  for (let i = 0; i < binario.length; i++) salida[i] = binario.charCodeAt(i);
  return salida;
}

/** Genera el par; la privada no es extraíble (`extractable: false`). */
export function generarPar(): Promise<CryptoKeyPair> {
  return crypto.subtle.generateKey(ALGORITMO_DE_CLAVE, false, ['sign', 'verify']);
}

/** Exporta la clave pública como JWK `{ kty, crv, x, y }`. */
export async function exportarPublica(par: CryptoKeyPair): Promise<ClavePublicaJwk> {
  const jwk = await crypto.subtle.exportKey('jwk', par.publicKey);
  return { kty: 'EC', crv: 'P-256', x: jwk.x as string, y: jwk.y as string };
}

/** Firma el texto del desafío con la clave privada y devuelve la firma P1363 en base64url. */
export async function firmarDesafio(privada: CryptoKey, desafio: string): Promise<string> {
  const firma = await crypto.subtle.sign(
    ALGORITMO_DE_FIRMA,
    privada,
    new TextEncoder().encode(desafio),
  );
  return aBase64Url(firma);
}
