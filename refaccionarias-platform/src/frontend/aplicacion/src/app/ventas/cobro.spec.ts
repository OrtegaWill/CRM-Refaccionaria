import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { VIGENCIA_DEL_LATIDO_MS, usarPestana } from '@nucleo/comun/diario-de-envios';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { AVISO_SIN_DIARIO, AVISO_SIN_SESION } from '@nucleo/comun/operacion-con-diario';
import type { CandadosLike, Pestana } from '@nucleo/comun/pestana';
import { adaptadorDePos } from '../credito/adaptador-de-pos';
import {
  PosServicio,
  anotarCobro,
  cobrosPendientesDe,
  renovarLatido,
  tomarCobro,
  type EntradaDeDiario,
} from '@nucleo/pos';
import { AnticiposServicio, VentasServicio } from '@nucleo/ventas';
import { conSesion, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { POS, VEN, configurarVen } from '../../pruebas/ven';
import {
  ControladorDeCobro,
  MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER,
  MENSAJE_COBRO_EN_OTRA_PESTANA,
  rutaDeCobro,
} from './cobro';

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
/** La sonda de la clave (H8, DEC-214): POST sin cuerpo a la ruta del envío original. */
const esSonda = (ruta: string) => (r: { url: string; method: string; body: unknown }) =>
  r.url === ruta && r.method === 'POST' && r.body === null;
const sondaNo = (p: Peticion) =>
  p.flush(
    { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
    { status: 400, statusText: 'Bad Request' },
  );
const sondaYaTenia = (p: Peticion) =>
  p.flush(
    { codigo: 'core.idempotencia.cuerpo_distinto', mensaje: 'x' },
    { status: 422, statusText: 'Unprocessable Entity' },
  );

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
    const entrada = enDiario()[0] as EntradaDeDiario;
    const recuperando = otra.recuperar(entrada);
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
    // H8: el 404 ya no basta; la sonda sale con la clave de la entrada y el 400 lo cierra.
    await esperar();
    const sonda = ctl.expectOne(esSonda(`${POS}/cobros`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(entrada.clave);
    sondaNo(sonda);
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

  it('H8 (Pendientes): otro cobro del mismo documento no sale mientras el anterior no se sabe', async () => {
    const { ctl, c, nuevo } = await montar();
    const cuerpo = cobroPropio();
    const id = cuerpo.documentoId;
    const primero = c.cobrarDocumento(cuerpo);
    await esperar();
    cortar(ctl.expectOne(`${POS}/cobros`));
    await primero;
    // Otra pantalla (Pendientes) intenta cobrar el mismo documento: primero pregunta por el anterior.
    const otra = nuevo();
    const envio = otra.cobrarDocumento({
      ...cuerpo,
      pagos: [{ ...cuerpo.pagos[0]!, pagoId: 'pg-2' }],
    });
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await esperar();
    // La sonda no contesta nada definitivo: no sale ningún cobro nuevo y la entrada sigue.
    ctl
      .expectOne(esSonda(`${POS}/cobros`))
      .flush({ codigo: 'core.operacion.reintentable' }, { status: 409, statusText: 'Conflict' });
    await envio;
    expect(otra.error()?.mensaje).toBe(MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER);
    expect(otra.fase()).toBe('captura');
    expect(documentos()).toEqual([id]);
    ctl.verify();
    c.descartar();
    otra.descartar();
  });

  it('H8 (Pendientes): con «no» de la sonda el anterior se libera y el nuevo sale con otra clave', async () => {
    const { ctl, c, nuevo } = await montar();
    const cuerpo = cobroPropio();
    const primero = c.cobrarDocumento(cuerpo);
    await esperar();
    const original = ctl.expectOne(`${POS}/cobros`);
    const claveVieja = original.request.headers.get('Idempotency-Key');
    cortar(original);
    await primero;
    c.descartar();
    const otra = nuevo();
    const envio = otra.cobrarDocumento(cuerpo);
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await esperar();
    const sonda = ctl.expectOne(esSonda(`${POS}/cobros`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(claveVieja);
    sondaNo(sonda);
    await esperar();
    const nuevoEnvio = ctl.expectOne((r) => r.url === `${POS}/cobros` && r.body !== null);
    expect(nuevoEnvio.request.headers.get('Idempotency-Key')).not.toBe(claveVieja);
    nuevoEnvio.flush({
      documentoId: cuerpo.documentoId,
      folio: 'AB-1',
      aplicado: 100,
      cambio: 0,
      saldoPorPagar: 0,
      pagos: [],
    });
    await envio;
    expect(otra.fase()).toBe('registrado');
    otra.descartar();
  });

  it('H8 (Pendientes): «cuerpo distinto» y la consulta ya lo ve: quedó registrado y no se cobra otra vez', async () => {
    const { ctl, c, nuevo } = await montar();
    const cuerpo = cobroPropio();
    const primero = c.cobrarDocumento(cuerpo);
    await esperar();
    cortar(ctl.expectOne(`${POS}/cobros`));
    await primero;
    c.descartar();
    const otra = nuevo();
    const envio = otra.cobrarDocumento(cuerpo);
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await esperar();
    sondaYaTenia(ctl.expectOne(esSonda(`${POS}/cobros`)));
    await esperar();
    responder['sí (200)'](ctl.expectOne(PAGO));
    await envio;
    expect(otra.fase()).toBe('registrado');
    expect(documentos()).toEqual([]);
    ctl.verify();
    otra.descartar();
  });

  it('H8: en la misma pestaña, tras el plazo vencido, consultar con 404 sondea y descarta el envío congelado (R3)', async () => {
    const { ctl, c } = await montar();
    const cuerpo = cobroPropio();
    const primero = c.cobrarDocumento(cuerpo);
    await esperar();
    const original = ctl.expectOne(`${POS}/cobros`);
    original.error(new DOMException('vencido', 'TimeoutError') as unknown as ProgressEvent);
    await primero;
    expect(c.fase()).toBe('por-confirmar');
    expect(c.hayEnvio).toBe(true);
    const consulta = c.consultar();
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await esperar();
    const sonda = ctl.expectOne(esSonda(`${POS}/cobros`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(
      original.request.headers.get('Idempotency-Key'),
    );
    sondaNo(sonda);
    await consulta;
    expect(c.fase()).toBe('no-registrado');
    expect(c.hayEnvio).toBe(false);
    expect(documentos()).toEqual([]);
    c.descartar();
  });

  it('H8 (C4): tras recargar, la venta a crédito se consulta y se sondea en /ven/documentos con su clave', async () => {
    const { ctl, c } = await montar();
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'credito',
      clave: 'k-credito',
      documentoId: 'doc-c',
      pagoIds: [],
    });
    const recuperando = c.recuperar(cobrosPendientesDe('ana')[0] as EntradaDeDiario);
    await esperar();
    responder['no (404)'](ctl.expectOne(`${VEN}/documentos/doc-c`));
    await esperar();
    const sonda = ctl.expectOne(esSonda(`${VEN}/documentos`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe('k-credito');
    sondaNo(sonda);
    await recuperando;
    expect(c.fase()).toBe('no-registrado');
    expect(documentos()).toEqual([]);
    ctl.verify();
    c.descartar();
  });

  it('H8 (C4): una «venta» sin pagos anotada por el cliente anterior no se sondea (ruta dudosa) y el 404 queda «desconocido»', async () => {
    const { ctl, c } = await montar();
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'venta',
      clave: 'k-vieja',
      documentoId: 'doc-v',
      pagoIds: [],
    });
    const recuperando = c.recuperar(cobrosPendientesDe('ana')[0] as EntradaDeDiario);
    await esperar();
    responder['no (404)'](ctl.expectOne(`${VEN}/documentos/doc-v`));
    await recuperando;
    expect(c.fase()).toBe('captura');
    expect(c.sinConfirmar().map((x) => x.documentoId)).toEqual(['doc-v']);
    expect(documentos()).toEqual(['doc-v']);
    ctl.verify();
    c.descartar();
  });

  it('B1 (C4): un «documento» guardado sin ruta (pudo ser la reversa de un abono) no se sondea: el 404 queda «desconocido»', async () => {
    const { ctl, c } = await montar();
    const recuperando = c.recuperar(anotada());
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await recuperando;
    ctl.expectNone(esSonda(`${POS}/cobros`));
    ctl.expectNone(esSonda(`${POS}/reembolsos`));
    expect(c.fase()).toBe('captura');
    expect(c.sinConfirmar().map((x) => x.documentoId)).toEqual(['doc-1']);
    expect(documentos()).toEqual(['doc-1']);
    // Consultar de nuevo tampoco lo da por «no».
    const otra = c.consultarSinConfirmar('doc-1');
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    expect(await otra).toBe('desconocido');
    expect(documentos()).toEqual(['doc-1']);
    ctl.verify();
    c.descartar();
  });

  it('N1: sin ruta, recuperada y con latido varias veces, sale de «desconocido» pasadas 24 h desde el envío y no antes', async () => {
    const { ctl, c } = await montar();
    const H = 3_600_000;
    const t0 = Date.now();
    const reloj = vi.spyOn(Date, 'now').mockReturnValue(t0);
    anotada();
    reloj.mockReturnValue(t0 + H);
    // Lo que se recupera ya trae un latido posterior a su envío.
    renovarLatido('doc-1', t0 + H);
    const recuperando = c.recuperar(cobrosPendientesDe('ana')[0] as EntradaDeDiario);
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await recuperando;
    expect(documentos()).toEqual(['doc-1']);
    // Cada vez que se abre Venta la entrada se toma de nuevo y su latido se renueva: el primer envío no cambia.
    for (const h of [6, 12, 23.9]) {
      reloj.mockReturnValue(t0 + h * H);
      tomarCobro('doc-1', t0 + h * H);
      renovarLatido('doc-1', t0 + h * H);
      expect(cobrosPendientesDe('ana')[0]?.enviadoEn).toBe(t0);
      const otra = c.consultarSinConfirmar('doc-1');
      await esperar();
      responder['no (404)'](ctl.expectOne(PAGO));
      expect(await otra).toBe('desconocido');
      expect(documentos()).toEqual(['doc-1']);
    }
    reloj.mockReturnValue(t0 + 24 * H + 1_000);
    const vencida = c.consultarSinConfirmar('doc-1');
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    expect(await vencida).not.toBe('desconocido');
    expect(documentos()).toEqual([]);
    ctl.verify();
    c.descartar();
  });

  it('N1: una entrada de antes, sin enviadoEn, lo fija una sola vez con el latido que traía', async () => {
    const { c } = await montar();
    const t0 = Date.now();
    anotada();
    const crudo = JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as Record<
      string,
      unknown
    >[];
    localStorage.setItem(
      'pos.diario-de-cobros',
      JSON.stringify(crudo.map((x) => ({ ...x, enviadoEn: undefined, latido: t0 }))),
    );
    expect(cobrosPendientesDe('ana')[0]?.enviadoEn).toBeUndefined();
    tomarCobro('doc-1', t0 + 60_000);
    expect(cobrosPendientesDe('ana')[0]?.enviadoEn).toBe(t0);
    renovarLatido('doc-1', t0 + 120_000);
    expect(cobrosPendientesDe('ana')[0]).toMatchObject({ enviadoEn: t0, latido: t0 + 120_000 });
    c.descartar();
  });

  it('B1 (C4): un «documento» con su ruta anotada se sondea en esa ruta (la reversa, en /pos/reembolsos)', async () => {
    const { ctl, c } = await montar();
    anotarCobro({
      usuarioId: 'ana',
      tipo: 'documento',
      clave: 'k-r',
      documentoId: 'op-1',
      pagoIds: ['pg-1'],
      ruta: 'reembolso',
    });
    const recuperando = c.recuperar(cobrosPendientesDe('ana')[0] as EntradaDeDiario);
    await esperar();
    responder['no (404)'](ctl.expectOne(PAGO));
    await esperar();
    const sonda = ctl.expectOne(esSonda(`${POS}/reembolsos`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe('k-r');
    sondaNo(sonda);
    await recuperando;
    ctl.expectNone(esSonda(`${POS}/cobros`));
    expect(c.fase()).toBe('no-registrado');
    expect(documentos()).toEqual([]);
    ctl.verify();
    c.descartar();
  });

  for (const [caso, ruta, anotada] of [
    ['sin ruta (reversa de hoy)', undefined, undefined],
    ['con ruta de reembolso', { tipo: 'reembolso' } as const, 'reembolso'],
  ] as const) {
    it(`B1: el cobro que sale por el adaptador de crédito ${caso} anota esa ruta, no la de /pos/cobros`, async () => {
      const { c } = await montar();
      const sinRed = {
        ok: false as const,
        error: { clase: 'sin-red' as const, mensaje: '', recargar: false },
      };
      const credito = new ControladorDeCobro(
        adaptadorDePos(TestBed.inject(PosServicio), () => Promise.resolve(sinRed), ruta),
        TestBed.inject(VentasServicio),
        () => 'ana',
      );
      await credito.cobrarDocumento(CUERPO);
      expect(enDiario()).toHaveLength(1);
      expect(enDiario()[0]?.tipo).toBe('documento');
      expect(enDiario()[0]?.ruta).toBe(anotada);
      credito.descartar();
      c.descartar();
    });
  }

  it('B1: el cobro de un documento desde el mostrador anota la ruta /pos/cobros', async () => {
    const { ctl, c } = await montar();
    const envio = c.cobrarDocumento(CUERPO);
    await esperar();
    expect(enDiario()[0]?.ruta).toBe('cobro');
    cortar(ctl.expectOne(`${POS}/cobros`));
    await envio;
    c.descartar();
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

describe('H8 (IT-267): ruta de la sonda del cobro (R5, C4)', () => {
  it('H8 (C4): la venta que se deja pendiente o a crédito se sondea en /ven/documentos, no en /pos/ventas', async () => {
    expect(rutaDeCobro('pendiente')).toEqual({ tipo: 'documento' });
    expect(rutaDeCobro('credito')).toEqual({ tipo: 'documento' });
    expect(rutaDeCobro('venta')).toEqual({ tipo: 'venta' });
    expect(rutaDeCobro('documento')).toEqual({ tipo: 'cobro' });
    expect(rutaDeCobro('anticipo')).toEqual({ tipo: 'cobro' });
  });
});

describe('IT-329 (H2): cobro de una pestaña cerrada, sin esperar la vigencia del latido', () => {
  const DIARIO = 'pos.diario-de-cobros';
  let anterior: Pestana | null = null;
  afterEach(() => {
    if (anterior) usarPestana(anterior);
    anterior = null;
    Reflect.deleteProperty(navigator, 'locks');
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  /** «Esta pestaña» y lo que dicen los candados de la dueña (`null`: sin Web Locks). */
  function conPestana(duenaViva: boolean | null): void {
    anterior = usarPestana({
      dueno: () => 'esta',
      lista: Promise.resolve(),
      vivaDe: async () => duenaViva,
    });
    if (duenaViva === null) return;
    const locks: CandadosLike = {
      request: async (nombre, _o, cuando) =>
        cuando(duenaViva && nombre === 'pos-pestana-otra' ? null : { name: nombre }),
      query: async () => ({ held: [] }),
    };
    Object.defineProperty(navigator, 'locks', { configurable: true, value: locks });
  }

  function deOtra(documentoId: string, antiguedadMs = 1000): EntradaDeDiario {
    const e: EntradaDeDiario = {
      usuarioId: 'ana',
      tipo: 'documento',
      ruta: 'cobro',
      clave: 'k-otra',
      documentoId,
      pagoIds: ['pg-1'],
      dueno: 'otra',
      latido: Date.now() - antiguedadMs,
    };
    localStorage.setItem(DIARIO, JSON.stringify([e]));
    return e;
  }
  const duenoGuardado = () =>
    (JSON.parse(localStorage.getItem(DIARIO) ?? '[]') as EntradaDeDiario[])[0]?.dueno;
  const noExiste = { status: 404, statusText: 'Not Found' };
  const cerrada = { status: 400, statusText: 'Bad Request' };

  async function montar(adaptar: (p: PosServicio) => PosServicio = (p) => p) {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const c = new ControladorDeCobro(
      adaptar(TestBed.inject(PosServicio)),
      TestBed.inject(VentasServicio),
      () => 'ana',
    );
    return { ctl, c };
  }

  it('IT-329: dueña cerrada y latido fresco: consulta, sondea y deja cobrar', async () => {
    conPestana(false);
    const { ctl, c } = await montar();
    const cuerpo = cobroPropio();
    deOtra(cuerpo.documentoId);
    void c.cobrarDocumento(cuerpo);
    await esperar();
    ctl.expectOne(PAGO).flush({}, noExiste);
    await esperar();
    const sonda = ctl.expectOne(esSonda(`${POS}/cobros`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe('k-otra');
    sonda.flush({ codigo: 'core.peticion_mal_formada' }, cerrada);
    await esperar();
    const nuevo = ctl.expectOne(`${POS}/cobros`);
    expect(nuevo.request.headers.get('Idempotency-Key')).not.toBe('k-otra');
    nuevo.error(new ProgressEvent('error'), { status: 0 });
    await esperar();
    c.descartar();
  });

  it('IT-329: dueña cerrada y la sonda no sabe (el original sigue): no sale otro cobro', async () => {
    conPestana(false);
    const { ctl, c } = await montar();
    const cuerpo = cobroPropio();
    deOtra(cuerpo.documentoId);
    void c.cobrarDocumento(cuerpo);
    await esperar();
    ctl.expectOne(PAGO).flush({}, noExiste);
    await esperar();
    ctl.expectOne(esSonda(`${POS}/cobros`)).error(new ProgressEvent('error'), { status: 0 });
    await esperar();
    ctl.expectNone(() => true);
    expect(c.error()?.mensaje).toBe(MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER);
    c.descartar();
  });

  for (const [caso, viva, antiguedad] of [
    ['dos pestañas vivas', true, 1000],
    ['dueña viva con el latido vencido (segundo plano)', true, 400_000],
    ['sin Web Locks y latido fresco', null, 1000],
  ] as const) {
    it(`IT-329: ${caso}: ni cobra ni consulta ni toma la entrada`, async () => {
      conPestana(viva);
      const { ctl, c } = await montar();
      const cuerpo = cobroPropio();
      const e = deOtra(cuerpo.documentoId, antiguedad);
      await c.cobrarDocumento(cuerpo);
      expect(c.error()?.mensaje).toBe(MENSAJE_COBRO_EN_OTRA_PESTANA);
      await c.recuperar(e);
      ctl.expectNone(() => true);
      expect(c.fase()).toBe('captura');
      expect(duenoGuardado()).toBe('otra');
    });
  }

  it('IT-329: sin Web Locks, vencido el latido se recupera como antes', async () => {
    conPestana(null);
    const { ctl, c } = await montar();
    const e = deOtra('doc-vencido', VIGENCIA_DEL_LATIDO_MS);
    const recuperando = c.recuperar(e);
    await esperar();
    ctl.expectOne(PAGO).flush({ folio: 'AB-000001' });
    await recuperando;
    expect(c.fase()).toBe('registrado');
  });

  it('IT-329: recuperar la entrada de una pestaña cerrada la consulta de inmediato', async () => {
    conPestana(false);
    const { ctl, c } = await montar();
    const recuperando = c.recuperar(deOtra('doc-cerrada'));
    await esperar();
    ctl.expectOne(PAGO).flush({ folio: 'AB-000001' });
    await recuperando;
    expect(c.fase()).toBe('registrado');
  });

  it('IT-329: un cobro que sale mientras se pregunta a los candados no queda pisado', async () => {
    let contestar: (viva: boolean) => void = () => undefined;
    conPestana(false);
    usarPestana({
      dueno: () => 'esta',
      lista: Promise.resolve(),
      vivaDe: () => new Promise<boolean>((r) => (contestar = r)),
    });
    const { ctl, c } = await montar();
    const recuperando = c.recuperar(deOtra('doc-cerrada'));
    const cuerpo = {
      ...cobroPropio(),
      pagos: [{ pagoId: 'pg-2', formaPagoId: 'EFE', importe: 1 }],
    };
    void c.cobrarDocumento(cuerpo);
    await esperar();
    const envio = ctl.expectOne(`${POS}/cobros`);
    const clave = envio.request.headers.get('Idempotency-Key');
    contestar(false);
    await esperar();
    // Sin la guarda saldría aquí la consulta de la entrada recuperada: falla limpio, sin colgarse.
    ctl.expectNone(() => true);
    await recuperando;
    expect(c.fase()).toBe('enviando');
    envio.error(new ProgressEvent('error'), { status: 0 });
    await esperar();
    const consulta = c.consultar();
    await esperar();
    ctl.expectOne(`${POS}/pagos/pg-2`).flush({}, noExiste);
    await esperar();
    const sonda = ctl.expectOne(esSonda(`${POS}/cobros`));
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(clave);
    sonda.flush({ codigo: 'core.peticion_mal_formada' }, cerrada);
    await consulta;
    c.descartar();
  });

  it('IT-329: sin sonda (adaptador de crédito sin ruta) un 404 inmediato no basta: se espera', async () => {
    conPestana(false);
    const { ctl, c } = await montar((p) =>
      adaptadorDePos(p, () => Promise.reject(new Error('no se envía'))),
    );
    const e = deOtra('doc-sin-sonda');
    await c.recuperar(e);
    ctl.expectNone(() => true);
    expect(duenoGuardado()).toBe('otra');
  });
});

describe('IT-1276: texto en usted', () => {
  it('el cobro anterior sin resolver pide volver a intentarlo en usted', () => {
    expect(MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER).toBe(
      'Hay un cobro anterior de este documento del que todavía no se sabe si quedó registrado. No se cobró nada: vuelva a intentarlo en un momento para consultarlo de nuevo.',
    );
  });
});
