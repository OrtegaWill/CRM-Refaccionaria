import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { VIGENCIA_DEL_LATIDO_MS } from '@nucleo/comun/diario-de-envios';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { AVISO_SIN_DIARIO, AVISO_SIN_SESION } from '@nucleo/comun/operacion-con-diario';
import { PosServicio, anotarCobro, cobrosPendientesDe, type EntradaDeDiario } from '@nucleo/pos';
import { AnticiposServicio, VentasServicio } from '@nucleo/ventas';
import { conSesion, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { POS, VEN, configurarVen } from '../../pruebas/ven';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { ControladorDeCobro, MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER } from './cobro';

const CUERPO = {
  documentoTipo: 'ven.documento' as const,
  documentoId: 'doc-1',
  pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', importe: 100 }],
};
const esperar = () => new Promise((r) => setTimeout(r, 20));
/**
 * Un cobro de un documento que ninguna otra prueba usa. Lo que está «en el aire» es del módulo y los archivos de prueba lo
 * comparten: con un identificador repetido, un envío que otra prueba dejó sin contestar cambia el resultado (IT-192).
 */
const cobroPropio = () => ({ ...CUERPO, documentoId: uuidV7() });

function llenar(): void {
  const escribirDeVerdad = Storage.prototype.setItem;
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
    if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
    throw new DOMException('lleno', 'QuotaExceededError');
  });
}

describe('Cobro sin espacio (SPEC-POS-001, DEC-195 y DEC-196)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  async function montar() {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const c = new ControladorDeCobro(
      TestBed.inject(PosServicio),
      TestBed.inject(VentasServicio),
      () => TestBed.inject(SesionServicio).usuario(),
    );
    return { ctl, c };
  }

  it('CP-POS-56: si el diario no se pudo escribir, el cobro no se envía', async () => {
    const { ctl, c } = await montar();
    llenar();
    void c.cobrarDocumento(CUERPO);
    await esperar();
    ctl.expectNone(() => true);
    expect(c.error()?.mensaje).toBe(AVISO_SIN_DIARIO);
    expect(c.fase()).toBe('captura');
    expect(c.hayEnvio).toBe(false);
  });

  it('CP-POS-56: sin usuario en sesión el cobro no se envía (no se podría anotar)', async () => {
    const ctl = configurarVen();
    const c = new ControladorDeCobro(
      TestBed.inject(PosServicio),
      TestBed.inject(VentasServicio),
      () => null,
    );
    void c.cobrarDocumento(CUERPO);
    await esperar();
    ctl.expectNone(() => true);
    expect(c.error()?.mensaje).toBe(AVISO_SIN_SESION);
    expect(c.hayEnvio).toBe(false);
  });

  it('CP-POS-56: lo que ya salió se repite aunque después se llene', async () => {
    const { ctl, c } = await montar();
    void c.cobrarDocumento(CUERPO);
    await esperar();
    ctl.expectOne(() => true).error(new ProgressEvent('error'), { status: 0 });
    await esperar();
    llenar();
    void c.reintentar();
    await esperar();
    ctl.expectOne(() => true).error(new ProgressEvent('error'), { status: 0 });
    c.descartar();
  });
});

const PAGO = `${POS}/pagos/pg-1`;
type Peticion = ReturnType<ReturnType<typeof configurarVen>['expectOne']>;
const cortar = (p: Peticion) => p.error(new ProgressEvent('error'), { status: 0 });
const responder = {
  'sí (200)': (p: Peticion) => p.flush({ folio: 'AB-000001', total: 100 }),
  'no (404)': (p: Peticion) =>
    p.flush({ codigo: 'x.no_existe' }, { status: 404, statusText: 'Not Found' }),
  'sin red': cortar,
};
const RESPUESTAS = ['sí (200)', 'no (404)', 'sin red'] as const;

describe('Cobro: lo que responde tarde (IT-184; SPEC-POS-001 §5.1, L27)', () => {
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  async function montar() {
    const ctl = configurarVen([], { banderas: { venPos: true, anticipos: true } });
    await conSesion(ctl, permisos('pos.cobro.registrar', 'ven.anticipo.recibir'));
    const nuevo = () =>
      new ControladorDeCobro(
        TestBed.inject(PosServicio),
        TestBed.inject(VentasServicio),
        () => 'ana',
        TestBed.inject(AnticiposServicio),
      );
    return { ctl, c: nuevo(), nuevo };
  }

  const enDiario = () => cobrosPendientesDe('ana');
  const documentos = () => enDiario().map((e) => e.documentoId);

  /** Lo que dejó en el diario una carga anterior de esta pestaña. */
  function anotada(usuarioId = 'ana'): EntradaDeDiario {
    anotarCobro({
      usuarioId,
      tipo: 'documento',
      clave: 'k-1',
      documentoId: 'doc-1',
      pagoIds: ['pg-1'],
    });
    return cobrosPendientesDe(usuarioId)[0] as EntradaDeDiario;
  }

  function sinRastro(c: ControladorDeCobro): void {
    expect(c.fase()).toBe('captura');
    expect(c.resuelto()).toBeNull();
    expect(c.error()).toBeNull();
    expect(c.sinConfirmar()).toEqual([]);
    expect(documentos()).toEqual(['doc-1']);
  }

  for (const caso of RESPUESTAS) {
    it(`CP-POS-56: consultar descartado y respondido «${caso}» no revive la fase ni toca el diario`, async () => {
      const { ctl, c } = await montar();
      void c.cobrarDocumento(CUERPO);
      await esperar();
      cortar(ctl.expectOne(`${POS}/cobros`));
      await esperar();
      const consulta = c.consultar();
      await esperar();
      const p = ctl.expectOne(PAGO);
      c.descartar();
      responder[caso](p);
      await consulta;
      sinRastro(c);
    });

    it(`CP-POS-56: recuperar descartado y respondido «${caso}» no aparta ni deja latidos`, async () => {
      const { ctl, c } = await montar();
      const e = anotada();
      vi.useFakeTimers();
      const recuperando = c.recuperar(e);
      await vi.advanceTimersByTimeAsync(0);
      const p = ctl.expectOne(PAGO);
      c.descartar();
      const antes = vi.getTimerCount();
      responder[caso](p);
      await recuperando;
      sinRastro(c);
      expect(vi.getTimerCount()).toBeLessThanOrEqual(antes);
      const latido = enDiario()[0]?.latido;
      await vi.advanceTimersByTimeAsync(60_000);
      expect(enDiario()[0]?.latido).toBe(latido);
    });

    it(`CP-POS-56: consultar un apartado, descartado y respondido «${caso}», no resuelve su entrada`, async () => {
      const { ctl, c } = await montar();
      const recuperando = c.recuperar(anotada());
      await esperar();
      cortar(ctl.expectOne(PAGO));
      await recuperando;
      expect(c.sinConfirmar().map((x) => x.documentoId)).toEqual(['doc-1']);
      const consulta = c.consultarSinConfirmar('doc-1');
      await esperar();
      const p = ctl.expectOne(PAGO);
      c.descartar();
      responder[caso](p);
      expect(await consulta).toBe('desconocido');
      sinRastro(c);
    });
  }

  it('CP-POS-56: la entrada de otra persona no se recupera (la lista se leyó antes de cambiar la sesión)', async () => {
    const { ctl, c } = await montar();
    await c.recuperar(anotada('beto'));
    ctl.expectNone(() => true);
    expect(c.sinConfirmar()).toEqual([]);
    expect(c.fase()).toBe('captura');
  });

  const ANTICIPO = (id: string) => ({
    documentoTipo: 'ven.anticipo' as const,
    documentoId: id,
    pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', importe: 100 }],
    anticipo: { importe: 100, clienteId: 'cl-1' },
  });
  it('BR-VEN-012: descartada a media consulta de un anticipo, ya no se pregunta por su pago', async () => {
    const { ctl, c } = await montar();
    const envio = c.recibirAnticipo(ANTICIPO('an-1'));
    await esperar();
    cortar(ctl.expectOne(`${POS}/cobros`));
    await envio;
    const consulta = c.consultar();
    await esperar();
    const p = ctl.expectOne(`${VEN}/anticipos/an-1`);
    c.descartar();
    p.flush({ folio: 'AN-000001' });
    await esperar();
    ctl.expectNone(() => true);
    await consulta;
    expect(c.fase()).toBe('captura');
    expect(c.resuelto()).toBeNull();
  });

  it('CP-POS-56: con el envío en el aire, un 404 no resuelve su entrada; cuando ya respondió, sí', async () => {
    const { ctl, c, nuevo } = await montar();
    const cuerpo = cobroPropio();
    const id = cuerpo.documentoId;
    const envio = c.cobrarDocumento(cuerpo);
    await esperar();
    const enVuelo = ctl.expectOne(`${POS}/cobros`);
    c.descartar();
    // La pantalla se abre otra vez antes de que llegue la respuesta.
    const otra = nuevo();
    const recuperando = otra.recuperar(enDiario()[0] as EntradaDeDiario);
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await recuperando;
    expect(documentos()).toEqual([id]);
    expect(otra.sinConfirmar().map((x) => x.documentoId)).toEqual([id]);
    const primera = otra.consultarSinConfirmar(id);
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    expect(await primera).toBe('desconocido');
    expect(documentos()).toEqual([id]);

    cortar(enVuelo);
    await envio;
    const segunda = otra.consultarSinConfirmar(id);
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    expect(await segunda).toBe('no');
    expect(documentos()).toEqual([]);
    otra.descartar();
  });

  it('CP-POS-56: consultar mientras el envío sigue sin responder no lo da por no registrado', async () => {
    const { ctl, c } = await montar();
    const cuerpo = cobroPropio();
    const id = cuerpo.documentoId;
    const envio = c.cobrarDocumento(cuerpo);
    await esperar();
    const enVuelo = ctl.expectOne(`${POS}/cobros`);
    const consulta = c.consultar();
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await consulta;
    expect(c.fase()).toBe('por-confirmar');
    expect(documentos()).toEqual([id]);
    cortar(enVuelo);
    await envio;
    c.descartar();
  });

  it('CP-POS-56: un envío que sale durante la consulta también impide darlo por no registrado (IT-192)', async () => {
    const { ctl, c, nuevo } = await montar();
    const cuerpo = cobroPropio();
    const id = cuerpo.documentoId;
    const primero = c.cobrarDocumento(cuerpo);
    await esperar();
    cortar(ctl.expectOne(`${POS}/cobros`));
    await primero;
    const consulta = c.consultar();
    await esperar();
    const otra = nuevo();
    const envio = otra.cobrarDocumento(cuerpo);
    await esperar();
    // IT-244 ciclo 2: la otra pantalla primero pregunta por el cobro anterior del diario; con 404 sale el suyo.
    const [p, previa] = ctl.match(PAGO);
    responder['no (404)'](previa);
    await esperar();
    const enVuelo = ctl.expectOne(`${POS}/cobros`);
    responder['no (404)'](p);
    await consulta;
    expect(c.fase()).toBe('por-confirmar');
    expect(documentos()).toEqual([id]);
    cortar(enVuelo);
    await envio;
    c.descartar();
    otra.descartar();
  });

  it('CP-POS-56: un envío que sale y termina sin respuesta durante la consulta tampoco deja darlo por no registrado (IT-230)', async () => {
    const { ctl, c, nuevo } = await montar();
    const cuerpo = cobroPropio();
    const id = cuerpo.documentoId;
    const primero = c.cobrarDocumento(cuerpo);
    await esperar();
    cortar(ctl.expectOne(`${POS}/cobros`));
    await primero;
    const consulta = c.consultar();
    await esperar();
    const otra = nuevo();
    const envio = otra.cobrarDocumento(cuerpo);
    await esperar();
    // IT-244 ciclo 2: la otra pantalla primero pregunta por el cobro anterior del diario; con 404 sale el suyo.
    const [p, previa] = ctl.match(PAGO);
    responder['no (404)'](previa);
    await esperar();
    cortar(ctl.expectOne(`${POS}/cobros`));
    await envio;
    responder['no (404)'](p);
    await consulta;
    expect(c.fase()).toBe('por-confirmar');
    expect(documentos()).toEqual([id]);
    // Ya sin nada que haya salido durante la pregunta, un 404 sí es «no quedó registrado».
    const segunda = c.consultar();
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await segunda;
    expect(c.fase()).toBe('no-registrado');
    c.descartar();
    otra.descartar();
  });

  for (const caso of ['envío', 'reintento'] as const) {
    it(`CP-POS-56: ${caso} descartado sigue latiendo pasada la vigencia y para cuando responde`, async () => {
      const { ctl, c } = await montar();
      vi.useFakeTimers();
      let envio = c.cobrarDocumento(CUERPO);
      await vi.advanceTimersByTimeAsync(0);
      if (caso === 'reintento') {
        cortar(ctl.expectOne(`${POS}/cobros`));
        await envio;
        envio = c.reintentar();
        await vi.advanceTimersByTimeAsync(0);
      }
      const enVuelo = ctl.expectOne(`${POS}/cobros`);
      c.descartar();
      await vi.advanceTimersByTimeAsync(VIGENCIA_DEL_LATIDO_MS + 20_000);
      expect(Date.now() - (enDiario()[0]?.latido ?? 0)).toBeLessThanOrEqual(5_000);
      cortar(enVuelo);
      await envio;
      const alResponder = enDiario()[0]?.latido;
      await vi.advanceTimersByTimeAsync(60_000);
      expect(enDiario()[0]?.latido).toBe(alResponder);
    });
  }
});

/** IT-244 ciclo 2: tras un vencimiento, un 404 no es «no registrado»; y otra pantalla no cobra a ciegas lo que quedó sin saber. */
describe('Cobro: vencido y después 404; cobro anterior en el diario (IT-244, ciclo 2)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  type R = ResultadoApi<unknown>;
  const VENCIDO: R = {
    ok: false,
    error: { clase: 'sin-red', codigo: 'cliente.plazo_vencido', mensaje: 'x', recargar: false },
  };
  const CAIDA: R = { ok: false, error: { clase: 'sin-red', mensaje: 'x', recargar: false } };
  const NO_ESTA: R = { ok: false, error: { clase: 'no-existe', mensaje: 'x', recargar: false } };
  const COBRADO: R = { ok: true, valor: { folio: 'ZQ-000417', total: 100, cambio: 0 } };

  function armar(envios: R[], consultas: R[]) {
    configurarVen();
    const claves: string[] = [];
    const cuerpos: unknown[] = [];
    const pos = {
      cobrarDocumento: vi.fn((c: unknown, k: string) => {
        cuerpos.push(c);
        claves.push(k);
        return Promise.resolve(envios.shift() ?? CAIDA);
      }),
      consultarPago: vi.fn(() => Promise.resolve(consultas.shift() ?? CAIDA)),
    };
    const nuevo = () =>
      new ControladorDeCobro(
        pos as unknown as PosServicio,
        {} as unknown as VentasServicio,
        () => 'ana-244',
      );
    return { pos, claves, cuerpos, nuevo };
  }

  it('vencido y después 404 no habilita cancelar ni cobrar otra vez: solo se repite el mismo envío', async () => {
    const { pos, claves, cuerpos, nuevo } = armar([VENCIDO, COBRADO], [NO_ESTA]);
    const c = nuevo();
    const cuerpo = cobroPropio();
    await c.cobrarDocumento(cuerpo);
    expect(c.fase()).toBe('por-confirmar');
    expect(c.vencido).toBe(true);
    await c.consultar();
    expect(c.fase()).toBe('por-confirmar');
    expect(c.error()?.codigo).toBe('cliente.plazo_vencido');
    expect(c.error()?.mensaje).toContain('Repite el mismo envío');
    c.cancelarEnvio();
    expect(c.fase()).toBe('por-confirmar');
    expect(c.hayEnvio).toBe(true);
    await c.cobrarDocumento({
      ...cuerpo,
      pagos: [{ pagoId: 'pg-otro', formaPagoId: 'EFE', importe: 100 }],
    });
    expect(pos.cobrarDocumento).toHaveBeenCalledTimes(1);
    expect(cobrosPendientesDe('ana-244').map((e) => e.documentoId)).toContain(cuerpo.documentoId);
    await c.reintentar();
    expect(claves).toHaveLength(2);
    expect(claves[1]).toBe(claves[0]);
    expect(cuerpos[1]).toEqual(cuerpos[0]);
    expect(c.fase()).toBe('registrado');
    expect(c.vencido).toBe(false);
  });

  it('una caída de red (sin vencimiento) y después 404 sigue dejando «no registrado»', async () => {
    const { nuevo } = armar([CAIDA], [NO_ESTA]);
    const c = nuevo();
    await c.cobrarDocumento(cobroPropio());
    await c.consultar();
    expect(c.fase()).toBe('no-registrado');
  });

  it('vencido y la pantalla se dejó: al volver, con 404 no sale otro cobro del documento', async () => {
    const { pos, nuevo } = armar([VENCIDO], [NO_ESTA, NO_ESTA]);
    const a = nuevo();
    const cuerpo = cobroPropio();
    await a.cobrarDocumento(cuerpo);
    a.descartar();
    const b = nuevo();
    await b.cobrarDocumento(cuerpo);
    expect(pos.cobrarDocumento).toHaveBeenCalledTimes(1);
    expect(b.error()?.mensaje).toBe(MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER);
    // Cada intento vuelve a preguntar; con 404 tras el vencimiento sigue sin salir.
    await b.cobrarDocumento(cuerpo);
    expect(pos.cobrarDocumento).toHaveBeenCalledTimes(1);
  });

  it('IT-243 rev. 2: con un cobro del documento sin resolver en el diario no sale otro con otra clave', async () => {
    const { pos, claves, nuevo } = armar([CAIDA, COBRADO], [CAIDA, NO_ESTA]);
    const a = nuevo();
    const cuerpo = cobroPropio();
    await a.cobrarDocumento(cuerpo);
    expect(a.fase()).toBe('por-confirmar');
    a.descartar(); // se salió de Pendientes con el envío sin respuesta
    const b = nuevo(); // y se volvió
    await b.cobrarDocumento(cuerpo);
    expect(pos.cobrarDocumento).toHaveBeenCalledTimes(1);
    expect(b.error()?.mensaje).toBe(MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER);
    expect(b.fase()).toBe('captura');
    // El servidor ya dice que el anterior no existe: ahora sí sale el nuevo.
    await b.cobrarDocumento(cuerpo);
    expect(pos.cobrarDocumento).toHaveBeenCalledTimes(2);
    expect(claves[1]).not.toBe(claves[0]);
    expect(b.fase()).toBe('registrado');
  });

  it('IT-244 (marca en el diario): vencido, recarga y 404: nada se habilita; repetir el mismo envío lo resuelve', async () => {
    const { pos, claves, cuerpos, nuevo } = armar([VENCIDO, COBRADO], [NO_ESTA, NO_ESTA]);
    const a = nuevo();
    const cuerpo = cobroPropio();
    await a.cobrarDocumento(cuerpo);
    expect(a.vencido).toBe(true);
    const marcada = () =>
      cobrosPendientesDe('ana-244').find((e) => e.documentoId === cuerpo.documentoId);
    expect(marcada()?.vencidoEn).toBeDefined();
    const dueno = marcada()?.dueno ?? '';

    // Recarga: la memoria de los módulos se pierde; el diario (localStorage) no.
    vi.resetModules();
    const fresco = await import('./cobro');
    const { cobrosPendientesDe: pendientes, usarPestana } = await import('@nucleo/pos');
    // La pestaña recargada conserva su dueño (la original ya no vive): sin esto se tomaría por un duplicado.
    usarPestana({ dueno: () => dueno, lista: Promise.resolve(), vivaDe: async () => null });
    const b = new fresco.ControladorDeCobro(
      pos as unknown as PosServicio,
      {} as unknown as VentasServicio,
      () => 'ana-244',
    );
    const entrada = pendientes('ana-244').find((e) => e.documentoId === cuerpo.documentoId);
    await b.recuperar(entrada as EntradaDeDiario);
    expect(b.fase()).not.toBe('no-registrado');
    expect(b.sinConfirmar().map((x) => x.documentoId)).toContain(cuerpo.documentoId);
    expect(marcada()).toBeDefined();
    // No sale otro cobro del documento.
    await b.cobrarDocumento({
      ...cuerpo,
      pagos: [{ pagoId: 'pg-otro', formaPagoId: 'EFE', importe: 100 }],
    });
    expect(pos.cobrarDocumento).toHaveBeenCalledTimes(1);
    expect(b.error()?.mensaje).toBe(fresco.MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER);
    expect(marcada()?.vencidoEn).toBeDefined();

    // El mismo envío, con la misma clave y el mismo cuerpo: la respuesta del servidor lo resuelve.
    await a.reintentar();
    expect(claves).toHaveLength(2);
    expect(claves[1]).toBe(claves[0]);
    expect(cuerpos[1]).toEqual(cuerpos[0]);
    expect(a.fase()).toBe('registrado');
    expect(marcada()).toBeUndefined();
  });

  it('IT-244: sin persona en sesión no se envía ni la venta a crédito (no se puede revisar el diario)', async () => {
    configurarVen();
    const ventas = { confirmarPendiente: vi.fn() };
    const c = new ControladorDeCobro(
      {} as unknown as PosServicio,
      ventas as unknown as VentasServicio,
      () => null,
    );
    await c.venderACredito({ documentoId: uuidV7() } as never);
    expect(ventas.confirmarPendiente).not.toHaveBeenCalled();
    expect(c.error()?.mensaje).toBe(AVISO_SIN_SESION);
  });

  it('IT-243 rev. 2: si el cobro anterior sí quedó registrado, no sale otro', async () => {
    const { pos, nuevo } = armar([CAIDA], [{ ok: true, valor: { folio: 'ZQ-000418' } }]);
    const a = nuevo();
    const cuerpo = cobroPropio();
    await a.cobrarDocumento(cuerpo);
    a.descartar();
    const b = nuevo();
    await b.cobrarDocumento(cuerpo);
    expect(pos.cobrarDocumento).toHaveBeenCalledTimes(1);
    expect(b.fase()).toBe('registrado');
    expect(b.resuelto()?.folio).toBe('ZQ-000418');
  });
});
