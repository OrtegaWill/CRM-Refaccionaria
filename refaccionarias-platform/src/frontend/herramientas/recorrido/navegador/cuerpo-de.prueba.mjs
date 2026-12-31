// IT-1075, retoque: si el navegador ya soltó el cuerpo de la respuesta, se vuelve a pedir desde la página.
import { describe, expect, it } from 'vitest';
import { cuerpoDe } from './cuerpo-de.mjs';

const URL_EQUIPO = 'https://127.0.0.1:1/api/v1/syn/equipo';

/** Página falsa: anota qué dirección se volvió a pedir y devuelve lo que daría `fetch` en la página. */
function pagina(cuerpo) {
  const pedidas = [];
  return {
    pedidas,
    evaluate: async (_funcion, url) => {
      pedidas.push(url);
      return cuerpo;
    },
  };
}

describe('cuerpoDe (IT-1075)', () => {
  it('con el cuerpo disponible lo devuelve y no vuelve a pedir nada', async () => {
    const p = pagina({ otro: true });
    const r = {
      json: async () => ({ autorizado: false, motivo: 'revocada' }),
      url: () => URL_EQUIPO,
    };
    expect(await cuerpoDe(p, r)).toEqual({ autorizado: false, motivo: 'revocada' });
    expect(p.pedidas).toEqual([]);
  });

  it('si el navegador ya soltó el cuerpo, lo vuelve a pedir a la misma dirección desde la página', async () => {
    const p = pagina({ autorizado: false, motivo: 'suspendida' });
    const r = {
      json: async () => {
        throw new Error(
          'Protocol error (Network.getResponseBody): No data found for resource with given identifier',
        );
      },
      url: () => URL_EQUIPO,
    };
    expect(await cuerpoDe(p, r)).toEqual({ autorizado: false, motivo: 'suspendida' });
    expect(p.pedidas).toEqual([URL_EQUIPO]);
  });

  it('si la segunda lectura también falla, el error sube', async () => {
    const p = {
      evaluate: async () => {
        throw new Error('sin red');
      },
    };
    const r = {
      json: async () => {
        throw new Error('No data found');
      },
      url: () => URL_EQUIPO,
    };
    await expect(cuerpoDe(p, r)).rejects.toThrow('sin red');
  });
});
