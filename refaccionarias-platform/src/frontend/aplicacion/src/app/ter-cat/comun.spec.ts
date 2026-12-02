import { MENSAJES_TER } from '@nucleo/terceros';
import { soloCambios } from './comun';

describe('soloCambios (IT-024): null explícito para vaciar, nada para lo no editado', () => {
  it('manda lo cambiado, null lo vaciado y omite lo igual', () => {
    const previo = { nombre: 'Ana', puesto: 'Compras', correo: null };
    expect(soloCambios({ nombre: 'Ana', puesto: null, correo: 'a@x.test' }, previo)).toEqual({
      puesto: null,
      correo: 'a@x.test',
    });
  });
  it('un campo que era null y sigue vacío no viaja', () => {
    expect(soloCambios({ correo: null }, { correo: null })).toEqual({});
  });
});

describe('Mensajes de TER con los códigos del servidor (IT-024)', () => {
  it.each([
    'ter.tercero.transicion_invalida',
    'ter.tercero.rol_no_asignado',
    'ter.condicion.moneda_no_valida',
    'ter.clasificacion.clave_repetida',
    'ter.tipo_unidad.clave_repetida',
  ])('%s tiene su texto', (codigo) => {
    expect(MENSAJES_TER[codigo]).toBeTruthy();
  });
  it('ter.unidad.transicion_invalida ya no existe: el servidor no la emite (una unidad de baja se reactiva)', () => {
    expect(MENSAJES_TER['ter.unidad.transicion_invalida']).toBeUndefined();
  });
});
