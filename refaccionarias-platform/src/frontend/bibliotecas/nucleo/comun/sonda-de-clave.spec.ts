import { HttpClient, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { ResultadoApi } from './llamar-api';
import {
  consultarConSonda,
  leerSonda,
  rutaDeSonda,
  sondarClave,
  type ConsultaConSonda,
} from './sonda-de-clave';

/** H8, opción B1 (DEC-214; SPEC-CORE-002 §5.1 comprobada por IT-251). Códigos con literales propios (L4). */
const error = (clase: string, codigo?: string): ResultadoApi<never> =>
  ({
    ok: false,
    error: { clase, ...(codigo ? { codigo } : {}), mensaje: '', recargar: false },
  }) as ResultadoApi<never>;
const MAL_FORMADA = error('regla', 'core.peticion_mal_formada');
const CUERPO_DISTINTO = error('regla', 'core.idempotencia.cuerpo_distinto');
const NO_EXISTE = error('no-existe');
const SI = { ok: true as const, valor: { folio: 'F-9' } };
const HORA = 3_600_000;

function caso(
  respuestas: ResultadoApi<unknown>[],
  sonda: ResultadoApi<unknown> | null,
  extra: Partial<ConsultaConSonda<unknown>> = {},
) {
  const consulta = vi.fn(async () => respuestas.shift() ?? NO_EXISTE);
  const sondar = vi.fn<(clave: string) => Promise<ResultadoApi<unknown>>>(
    async () => sonda ?? error('servidor'),
  );
  const o: ConsultaConSonda<unknown> = {
    consulta,
    sonda: sonda === null ? null : sondar,
    clave: { clave: 'clave-de-la-entrada', desde: 1_000 },
    enElAire: () => false,
    ahora: () => 1_000 + HORA,
    ...extra,
  };
  return { consulta, sondar, correr: () => consultarConSonda(o) };
}

describe('H8 (IT-267): lectura de la sonda', () => {
  it('400 «petición mal formada» es «no»; 422 «cuerpo distinto» es «ya tenía respuesta»', () => {
    expect(leerSonda(MAL_FORMADA)).toBe('no');
    expect(leerSonda(CUERPO_DISTINTO)).toBe('ya-tenia');
  });

  // Mutación: «cualquier 4xx cuenta como no».
  for (const [nombre, r] of [
    ['403 guardado (C1)', error('permiso')],
    ['409 en proceso', error('conflicto', 'core.idempotencia.en_proceso')],
    [
      '409 reintentable (espera agotada del candado)',
      error('conflicto', 'core.operacion.reintentable'),
    ],
    ['428', error('autorizacion', 'core.autorizacion.requerida')],
    ['401', error('sesion')],
    ['404', NO_EXISTE],
    ['422 de otra regla', error('regla', 'ven.calculo.desactualizado')],
    ['5xx', error('servidor')],
    ['sin red', error('sin-red')],
    ['plazo vencido', error('sin-red', 'cliente.plazo_vencido')],
    ['2xx', { ok: true as const, valor: null }],
  ] as const) {
    it(`${nombre} es desconocido`, () => {
      expect(leerSonda(r as ResultadoApi<unknown>)).toBe('desconocido');
    });
  }

  it('cada operación sondea su propia ruta (R5, C4)', () => {
    expect(rutaDeSonda({ tipo: 'venta' })).toBe('/pos/ventas');
    expect(rutaDeSonda({ tipo: 'documento' })).toBe('/ven/documentos');
    expect(rutaDeSonda({ tipo: 'cobro' })).toBe('/pos/cobros');
    expect(rutaDeSonda({ tipo: 'movimiento', turnoId: 't 1' })).toBe(
      '/pos/turnos/t%201/movimientos',
    );
    expect(rutaDeSonda({ tipo: 'reembolso' })).toBe('/pos/reembolsos');
    expect(rutaDeSonda({ tipo: 'cancelacion', documentoId: 'd-1' })).toBe(
      '/ven/documentos/d-1/cancelar',
    );
    expect(rutaDeSonda({ tipo: 'devolucion' })).toBe('/ven/devoluciones');
    expect(rutaDeSonda({ tipo: 'aplicar-anticipo', anticipoId: 'a-1' })).toBe(
      '/ven/anticipos/a-1/aplicar',
    );
    expect(rutaDeSonda({ tipo: 'devolver-anticipo', anticipoId: 'a-1' })).toBe(
      '/ven/anticipos/a-1/devolver',
    );
  });
});

describe('H8 (IT-267): la sonda sale sin cuerpo, a la misma ruta y con la misma clave', () => {
  it('POST con cuerpo nulo y la clave de la entrada', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpClient);
    const ctl = TestBed.inject(HttpTestingController);
    const r = sondarClave(http, '/api/v1', { tipo: 'venta' }, 'clave-guardada');
    const q = ctl.expectOne('/api/v1/pos/ventas');
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toBeNull();
    expect(q.request.headers.get('Idempotency-Key')).toBe('clave-guardada');
    q.flush(
      { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
      { status: 400, statusText: 'Bad Request' },
    );
    expect(leerSonda(await r)).toBe('no');
  });
});

describe('H8 (IT-267): consultar y luego sondear (R1 a R4, C2)', () => {
  it('200 es «sí» y no se sondea', async () => {
    const c = caso([SI], MAL_FORMADA);
    expect((await c.correr())?.existe).toBe('si');
    expect(c.sondar).not.toHaveBeenCalled();
  });

  it('sin sonda (compras, inventarios) un 404 sigue siendo «no»', async () => {
    const c = caso([NO_EXISTE], null);
    expect(await c.correr()).toMatchObject({ existe: 'no', cerrada: false });
  });

  // Mutaciones: «404 sin sonda da no» y «sonda con clave nueva».
  it('con sonda, el 404 solo no es «no»: se sondea con la clave de la entrada y el 400 lo cierra', async () => {
    const c = caso([NO_EXISTE], MAL_FORMADA);
    expect(await c.correr()).toMatchObject({ existe: 'no', cerrada: true });
    expect(c.sondar).toHaveBeenCalledExactlyOnceWith('clave-de-la-entrada');
  });

  it('con sonda y sin clave conocida el 404 queda desconocido', async () => {
    const c = caso([NO_EXISTE], MAL_FORMADA, { clave: null });
    expect((await c.correr())?.existe).toBe('desconocido');
    expect(c.sondar).not.toHaveBeenCalled();
  });

  // Mutación: «cuerpo distinto sin volver a consultar».
  it('422 «cuerpo distinto»: se consulta otra vez; 200 es «sí»', async () => {
    const c = caso([NO_EXISTE, SI], CUERPO_DISTINTO);
    expect((await c.correr())?.existe).toBe('si');
    expect(c.consulta).toHaveBeenCalledTimes(2);
  });

  it('422 «cuerpo distinto» y la consulta sigue en 404: «no» (la clave tenía un rechazo guardado)', async () => {
    const c = caso([NO_EXISTE, NO_EXISTE], CUERPO_DISTINTO);
    expect(await c.correr()).toMatchObject({ existe: 'no', cerrada: true });
  });

  it('422 «cuerpo distinto» y la segunda consulta falla: desconocido', async () => {
    const c = caso([NO_EXISTE, error('sin-red')], CUERPO_DISTINTO);
    expect((await c.correr())?.existe).toBe('desconocido');
  });

  it('una sonda sin respuesta definitiva deja todo desconocido', async () => {
    const c = caso([NO_EXISTE], error('conflicto', 'core.idempotencia.en_proceso'));
    expect(await c.correr()).toMatchObject({ existe: 'desconocido', cerrada: false });
  });

  it('un error de la consulta que no es 404 no sondea', async () => {
    const c = caso([error('servidor')], MAL_FORMADA);
    expect((await c.correr())?.existe).toBe('desconocido');
    expect(c.sondar).not.toHaveBeenCalled();
  });

  // Mutación: «sondear con el envío en el aire» (también esperando una autorización: la llamada sigue pendiente, C3).
  it('con el envío en el aire, antes o al llegar la consulta, no se sondea', async () => {
    const antes = caso([NO_EXISTE], MAL_FORMADA, { enElAire: () => true });
    expect((await antes.correr())?.existe).toBe('desconocido');
    expect(antes.sondar).not.toHaveBeenCalled();
    let vuela = false;
    const despues = caso([], MAL_FORMADA, { enElAire: () => vuela });
    despues.consulta.mockImplementationOnce(async () => {
      vuela = true;
      return NO_EXISTE;
    });
    expect((await despues.correr())?.existe).toBe('desconocido');
    expect(despues.sondar).not.toHaveBeenCalled();
  });

  // Mutación: «sondear pasadas 24 h» (C2).
  it('pasadas 24 h desde el envío no se sondea: manda la consulta', async () => {
    const c = caso([NO_EXISTE], CUERPO_DISTINTO, { ahora: () => 1_000 + 24 * HORA });
    expect(await c.correr()).toMatchObject({ existe: 'no', cerrada: true });
    expect(c.sondar).not.toHaveBeenCalled();
    const antes = caso([NO_EXISTE], MAL_FORMADA, { ahora: () => 1_000 + 24 * HORA - 1 });
    await antes.correr();
    expect(antes.sondar).toHaveBeenCalledTimes(1);
  });

  it('descartada a media consulta no sigue preguntando', async () => {
    const c = caso([NO_EXISTE], MAL_FORMADA, { vigente: () => false });
    expect(await c.correr()).toBeNull();
    expect(c.sondar).not.toHaveBeenCalled();
  });
});
