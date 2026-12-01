import {
  ALGORITMO_DE_CLAVE,
  ALGORITMO_DE_FIRMA,
  aBase64Url,
  deBase64Url,
  exportarPublica,
  firmarDesafio,
  generarPar,
} from './claves';

/** Desafío de 32 bytes aleatorios en base64url, como el del servidor (SPEC-SYN-001 §5). */
function desafioDePrueba(): string {
  return aBase64Url(crypto.getRandomValues(new Uint8Array(32)));
}

describe('Par de claves de la PC (IT-017, SPEC-SYN-001 §5 y §9)', () => {
  describe('criterio 2: la privada no es extraíble; la pública sale como JWK', () => {
    it('AC-SYN-01: la clave privada es no extraíble y exportarla falla', async () => {
      const par = await generarPar();
      expect(par.privateKey.extractable).toBe(false);
      await expect(crypto.subtle.exportKey('jwk', par.privateKey)).rejects.toThrow();
      await expect(crypto.subtle.exportKey('pkcs8', par.privateKey)).rejects.toThrow();
      await expect(crypto.subtle.exportKey('raw', par.privateKey)).rejects.toThrow();
    });

    it('la privada solo firma y es ECDSA P-256', async () => {
      const par = await generarPar();
      expect(par.privateKey.usages).toEqual(['sign']);
      expect(par.privateKey.algorithm).toMatchObject({ name: 'ECDSA', namedCurve: 'P-256' });
    });

    it('la pública se exporta como JWK con kty, crv, x y y (y nada más)', async () => {
      const jwk = await exportarPublica(await generarPar());
      expect(Object.keys(jwk).sort()).toEqual(['crv', 'kty', 'x', 'y']);
      expect(jwk.kty).toBe('EC');
      expect(jwk.crv).toBe('P-256');
      // Coordenadas de 32 bytes en base64url, sin relleno.
      expect(jwk.x).toMatch(/^[A-Za-z0-9_-]{43}$/);
      expect(jwk.y).toMatch(/^[A-Za-z0-9_-]{43}$/);
      expect(JSON.stringify(jwk)).not.toContain('"d"');
    });
  });

  describe('criterio 3: la firma es verificable con el contrato de §5', () => {
    async function verificar(par: CryptoKeyPair, desafio: string, firma: string) {
      const publica = await crypto.subtle.importKey(
        'jwk',
        await exportarPublica(par),
        { name: 'ECDSA', namedCurve: 'P-256' },
        false,
        ['verify'],
      );
      return crypto.subtle.verify(
        { name: 'ECDSA', hash: 'SHA-256' },
        publica,
        deBase64Url(firma),
        new TextEncoder().encode(desafio),
      );
    }

    it('AC-SYN-01: ECDSA P-256 con SHA-256 sobre el UTF-8 del desafío, P1363 de 64 bytes en base64url', async () => {
      const par = await generarPar();
      const desafio = desafioDePrueba();
      const firma = await firmarDesafio(par.privateKey, desafio);
      expect(firma).toMatch(/^[A-Za-z0-9_-]+$/);
      expect(deBase64Url(firma).length).toBe(64); // r‖s, 32 bytes cada uno
      expect(await verificar(par, desafio, firma)).toBe(true);
    });

    it('la firma no vale para otro desafío ni para otra PC', async () => {
      const par = await generarPar();
      const otra = await generarPar();
      const desafio = desafioDePrueba();
      const firma = await firmarDesafio(par.privateKey, desafio);
      expect(await verificar(par, desafioDePrueba(), firma)).toBe(false);
      expect(await verificar(otra, desafio, firma)).toBe(false);
    });

    it('se firma el TEXTO del desafío (UTF-8), no los bytes que decodifica', async () => {
      const par = await generarPar();
      const desafio = desafioDePrueba();
      const firma = await firmarDesafio(par.privateKey, desafio);
      const publica = await crypto.subtle.importKey(
        'jwk',
        await exportarPublica(par),
        { name: 'ECDSA', namedCurve: 'P-256' },
        false,
        ['verify'],
      );
      const sobreBytesDecodificados = await crypto.subtle.verify(
        { name: 'ECDSA', hash: 'SHA-256' },
        publica,
        deBase64Url(firma),
        deBase64Url(desafio),
      );
      expect(sobreBytesDecodificados).toBe(false);
    });
  });

  describe('base64url', () => {
    it('ida y vuelta sin relleno ni + ni /', () => {
      const bytes = new Uint8Array([251, 255, 254, 0, 1, 2, 3]);
      const texto = aBase64Url(bytes);
      expect(texto).not.toMatch(/[+/=]/);
      expect(Array.from(deBase64Url(texto))).toEqual(Array.from(bytes));
    });
  });
});

describe('Algoritmos fijados (SPEC-SYN-001 §5; ADR-016)', () => {
  it('la clave es ECDSA P-256 y la firma ECDSA con SHA-256, con literales propios', () => {
    expect(ALGORITMO_DE_CLAVE).toEqual({ name: 'ECDSA', namedCurve: 'P-256' });
    expect(ALGORITMO_DE_FIRMA).toEqual({ name: 'ECDSA', hash: 'SHA-256' });
  });
});
