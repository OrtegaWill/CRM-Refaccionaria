import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  FORMA_EFECTIVO,
  FORMAS_URL,
  MOTIVOS_URL,
  POS,
  TURNO_ABIERTO,
  VEN,
  PERMISOS_DE_CAJA,
} from '../../pruebas/ven';
import { abrirComprobante } from './comprobante';
import { FormasDePago } from './catalogos-pos';
import { DevolucionPanel } from './devolucion-panel';
import { CancelacionPanel } from './cancelacion-panel';
import { DialogoDeEspera } from './dialogos-venta';
import { Documentos } from './documentos';
import { ArqueoDialogo } from './turno-dialogos';
import { TurnoActual } from './turno-actual';
import { Turnos } from './turnos';

/** Auditoría de las pantallas del POS (IT-244; H3-H6 y H9-H12). SPEC-POS-001, SPEC-VEN-001. */
const ROTO = { status: 500, statusText: 'x' };
const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const AJENO = {
  ...TURNO_ABIERTO,
  id: 't-7',
  cajero: { id: 'u-7', nombre: 'Cajero de prueba' },
};
const CORTE = {
  id: 'ct-1',
  tipo: 'corte',
  estado: 'vigente',
  declarado: [{ formaPagoId: 'EFE', importe: 900 }],
  esperado: [{ formaPagoId: 'EFE', importe: 912.35 }],
  diferencia: [{ formaPagoId: 'EFE', importe: -12.35 }],
  diferenciaTotal: -12.35,
  tolerancia: 0,
  realizadoPor: { id: 'u1', nombre: 'Supervisora de prueba' },
  realizadoEn: '2026-12-03T08:00:00-06:00',
  declaraciones: 1,
  motivo: 'x',
};
const CERRADO = { ...AJENO, estado: 'cerrado', cerradoEn: CORTE.realizadoEn, version: 3 };
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 264,
  descuentoTotal: 0,
  impuestos: 42.24,
  total: 306.24,
  saldoPorPagar: 0,
  aCredito: false,
  importeACredito: 0,
  creadoEn: '2026-12-02T09:30:00-06:00',
  version: 3,
  lineas: [
    {
      id: 'l-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      unidad: { clave: 'PZA', nombre: 'Pieza' },
      cantidad: 3,
      cantidadDevuelta: 0,
      precioLista: 100,
      precioAplicado: 88,
      descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
      importe: 306.24,
    },
  ],
};
const CALCULO = {
  documentoId: 'doc-1',
  lineas: [{ lineaId: 'l-1', cantidad: 1, importe: 117.5 }],
  importeDevolucion: 117.5,
  desglose: {
    absorbidoPorSaldoPendiente: 0,
    absorbidoPorCredito: 0,
    aResolver: 117.5,
    aPagosDeCaja: 117.5,
    aSaldoFavorAplicado: 0,
    aAnticipos: 0,
  },
  requiereAutorizacion: [],
  version: 3,
};
const LOS_PAGOS = {
  pagos: [
    {
      pagoId: 'pg-1',
      formaPagoId: 'f-1',
      descripcion: 'Efectivo',
      importe: 306.24,
      cambio: 0,
      reembolsado: 0,
      reembolsable: 306.24,
    },
  ],
  turnoActual: { abierto: true, deDiaAnterior: false },
};
const MOTIVO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  tipo: 'devolucionVenta',
  activo: true,
};

const esperar = (ms: number) => new Promise((r) => setTimeout(r, ms));
const q = (raiz: ParentNode, s: string) => raiz.querySelector(s) as HTMLButtonElement | null;

async function sesion(p: string[], banderas: Record<string, boolean> = { venPos: true }) {
  const ctl = configurar([], { banderas });
  await conSesion(ctl, permisos(...p));
  return ctl;
}

describe('IT-244: auditoría de las pantallas del POS', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  const CORTAR = ['pos.turno.abrir', 'pos.corte.realizar', 'pos.corte.autorizar_diferencia'];
  async function turnos(propio: 'bien' | 'falla' = 'bien') {
    const ctl = await sesion(CORTAR);
    const f = TestBed.createComponent(Turnos);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos?pagina=1&tamano=50`).flush(pagina([AJENO]));
    const actual = ctl.expectOne(`${POS}/turnos/actual`);
    if (propio === 'bien') actual.flush(TURNO_ABIERTO);
    else actual.flush({}, ROTO);
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }
  async function corteSinRespuesta() {
    const m = await turnos();
    boton(m.el, 'Cerrar el turno de Cajero de prueba')?.click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([FORMA_EFECTIVO], 200));
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '900');
    escribir(campoPorEtiqueta(capa(), 'Motivo del corte'), 'x');
    await asentar(m.f);
    q(capa(), '[data-cerrar-turno]')?.click();
    await asentar(m.f);
    const envio = m.ctl.expectOne(`${POS}/turnos/t-7/corte`);
    envio.error(new ProgressEvent('error'));
    await asentar(m.f);
    return { ...m, envio };
  }

  it('H3: respuesta perdida de un corte hecho: consulta el turno y muestra el corte con el mismo envío', async () => {
    const m = await corteSinRespuesta();
    m.ctl.expectOne(`${POS}/turnos/t-7`).flush(CERRADO);
    await asentar(m.f);
    const otra = m.ctl.expectOne(`${POS}/turnos/t-7/corte`);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      m.envio.request.headers.get('Idempotency-Key'),
    );
    expect(otra.request.body).toEqual(m.envio.request.body);
    otra.flush(
      { codigo: 'pos.corte.ya_registrado', corte: CORTE },
      { status: 409, statusText: 'x' },
    );
    await asentar(m.f);
    // El 409 trae el corte guardado: se vuelve a leer el turno y se muestra.
    expect(capa().querySelector('[data-corte-ya-estaba]')).not.toBeNull();
    expect(capa().querySelector('[data-diferencia]')?.textContent).toContain('12.35');
  });

  it('H3: si la consulta también falla, al cerrar el diálogo se vuelve a leer la lista', async () => {
    const m = await corteSinRespuesta();
    m.ctl.expectOne(`${POS}/turnos/t-7`).flush({}, ROTO);
    await asentar(m.f);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/turnos?pagina=1&tamano=50`);
  });

  it('H11: el arqueo con algo contado pregunta antes de cerrarse y no se cierra a media petición', async () => {
    const ctl = await sesion(PERMISOS_DE_CAJA);
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(ArqueoDialogo, {
      titulo: 'Arqueo',
      datos: { turnoId: 't-1' },
    });
    await esperar(20);
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([FORMA_EFECTIVO], 200));
    await esperar(20);
    escribir(campoPorEtiqueta(capa(), 'Contado en Efectivo'), '10');
    await esperar(20);
    q(capa(), '[aria-label="Cerrar"]')?.click();
    await esperar(20);
    expect(boton(document.body, 'Salir y descartar')).toBeTruthy();
    boton(document.body, 'Cancelar')?.click();
    await esperar(20);
    q(document.body, '[data-guardar-arqueo]')?.click();
    await esperar(20);
    ctl.expectOne(`${POS}/turnos/t-1/arqueo`);
    expect(await ref.intentarCerrar()).toBeFalsy();
    expect(document.body.querySelector('[data-guardar-arqueo]')).not.toBeNull();
  });

  it('H4: movimientos o cajas que fallan no se pintan como vacío y se pueden reintentar', async () => {
    const ctl = await sesion(PERMISOS_DE_CAJA);
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    ctl.expectOne((r) => r.url.endsWith('/movimientos')).flush({}, ROTO);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-sin-movimientos]')).toBeNull();
    q(el, '[data-reintentar-movimientos]')?.click();
    await asentar(f);
    ctl
      .expectOne(`${POS}/turnos/actual`)
      .flush({ codigo: 'pos.turno.no_abierto' }, { status: 404, statusText: 'x' });
    await asentar(f);
    ctl.expectOne((r) => r.url === `${POS}/cajas`).flush({}, ROTO);
    await asentar(f);
    expect(el.querySelector('[data-sin-cajas]')).toBeNull();
    expect(el.querySelector('[data-reintentar-cajas]')).not.toBeNull();
  });

  it('H4: ventas en espera que no se pudieron leer no dicen «No hay ventas en espera»', async () => {
    const ctl = await sesion(['ven.venta.crear']);
    TestBed.inject(SuperposicionServicio).abrirDialogo(DialogoDeEspera, { titulo: 'Espera' });
    await esperar(20);
    ctl.expectOne((r) => r.url.includes('/ventas-espera')).flush({}, ROTO);
    await esperar(20);
    expect(capa().textContent).not.toContain('No hay ventas en espera');
    q(capa(), '[data-reintentar-espera]')?.click();
    await esperar(20);
    ctl.expectOne((r) => r.url.includes('/ventas-espera'));
  });

  it('H5: con reembolso no se registra sin los pagos leídos; hay reintento y `requiere_caja` los relee', async () => {
    const ctl = await sesion(['ven.devolucion.registrar'], { venPos: true, devoluciones: true });
    const f = TestBed.createComponent(DevolucionPanel);
    f.componentRef.setInput('doc', DOC);
    f.detectChanges();
    ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([MOTIVO]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    escribir(el.querySelector('[data-devolver]'), '1');
    await asentar(f);
    await esperar(300);
    ctl.expectOne(`${VEN}/devoluciones/calcular`).flush(CALCULO);
    await asentar(f);
    const registrar = () => q(el, '[data-registrar]') as HTMLButtonElement;
    expect(registrar().disabled).toBe(true);
    ctl.expectOne((r) => r.url === PAGOS).flush({}, ROTO);
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([]));
    await asentar(f);
    expect(registrar().disabled).toBe(true);
    q(el, '[data-reintentar-pagos]')?.click();
    await asentar(f);
    ctl.expectOne((r) => r.url === PAGOS).flush(LOS_PAGOS);
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([]));
    await asentar(f);
    expect(registrar().disabled).toBe(false);
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      destinos: { set(v: object): void };
      resolucion: { set(v: string): void };
    };
    c.motivoId.set('mo-1');
    c.destinos.set({ 'l-1': 'vendible' });
    c.resolucion.set('saldoFavor');
    await asentar(f);
    await esperar(300);
    ctl.expectOne(`${VEN}/devoluciones/calcular`).flush(CALCULO);
    await asentar(f);
    registrar().click();
    await asentar(f);
    ctl
      .expectOne(`${VEN}/devoluciones`)
      .flush({ codigo: 'ven.operacion.requiere_caja' }, { status: 422, statusText: 'x' });
    await asentar(f);
    await esperar(300);
    ctl.expectOne(`${VEN}/devoluciones/calcular`);
  });

  async function detalle() {
    const ctl = await sesion(['ven.venta.crear', 'ven.venta.cancelar'], {
      venPos: true,
      devoluciones: true,
    });
    const f = TestBed.createComponent(Documentos);
    f.detectChanges();
    ctl.expectOne(`${VEN}/documentos?pagina=1&tamano=50`).flush(pagina([DOC]));
    await asentar(f);
    boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')?.click();
    await asentar(f);
    return { f, ctl };
  }

  it('H10: el detalle del documento muestra la carga y deja reintentar', async () => {
    const m = await detalle();
    expect(capa().querySelector('ui-esqueleto')).not.toBeNull();
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush({}, ROTO);
    await asentar(m.f);
    q(capa(), '[data-reintentar-detalle]')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
    await asentar(m.f);
    expect(capa().querySelector('[data-error-detalle]')).toBeNull();
  });

  it('H6: el panel con algo capturado pregunta antes de cerrarse, y enviando no se cierra', async () => {
    const m = await detalle();
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
    await asentar(m.f);
    q(capa(), '[data-cancelar]')?.click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([MOTIVO]));
    m.ctl.expectOne((r) => r.url === PAGOS).flush(LOS_PAGOS);
    m.ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([]));
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Observaciones (opcional)'), 'algo');
    await asentar(m.f);
    q(capa(), '[aria-label="Cerrar"]')?.click();
    await asentar(m.f);
    expect(boton(document.body, 'Salir y descartar')).toBeTruthy();
    boton(document.body, 'Cancelar')?.click();
    await asentar(m.f);
    expect(document.body.querySelector('[data-cancelar-venta]')).not.toBeNull();
  });

  it('H6: mientras la cancelación sale, la X no cierra ni pregunta', async () => {
    const m = await detalle();
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
    await asentar(m.f);
    q(capa(), '[data-cancelar]')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(pagina([{ ...MOTIVO, tipo: 'cancelacionVenta' }]));
    m.ctl.expectOne((r) => r.url === PAGOS).flush({ ...LOS_PAGOS, pagos: [] });
    m.ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([]));
    await asentar(m.f);
    // Sin motivo elegido no sale nada: se elige por el panel.
    await elegirOpcion(() => asentar(m.f), capa(), 'Motivo de la cancelación', 'Motivo de prueba');
    q(capa(), '[data-cancelar-venta]')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${VEN}/documentos/doc-1/cancelar`);
    q(capa(), '[aria-label="Cerrar"]')?.click();
    await asentar(m.f);
    expect(boton(document.body, 'Salir y descartar')).toBeFalsy();
    expect(document.body.querySelector('[data-cancelar-venta]')).not.toBeNull();
  });

  it('H10: la cancelación deja reintentar los pagos', async () => {
    const ctl = await sesion(['ven.venta.cancelar'], { venPos: true, devoluciones: true });
    const f = TestBed.createComponent(CancelacionPanel);
    f.componentRef.setInput('doc', DOC);
    f.detectChanges();
    ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([MOTIVO]));
    ctl.expectOne((r) => r.url === PAGOS).flush({}, ROTO);
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([]));
    await asentar(f);
    q(f.nativeElement, '[data-reintentar-pagos]')?.click();
    await asentar(f);
    ctl.expectOne((r) => r.url === PAGOS);
  });

  it('H10: un catálogo de formas vacío se vuelve a leer y el arqueo ofrece consultarlo', async () => {
    const ctl = await sesion(PERMISOS_DE_CAJA);
    TestBed.inject(SuperposicionServicio).abrirDialogo(ArqueoDialogo, {
      titulo: 'Arqueo',
      datos: { turnoId: 't-1' },
    });
    await esperar(20);
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([]));
    await esperar(20);
    expect(capa().querySelector('[data-reintentar-formas]')).not.toBeNull();
    void TestBed.inject(FormasDePago).asegurar();
    ctl.expectOne((r) => r.url === FORMAS_URL);
  });

  it('H9: el comprobante de reembolso de una venta no habla de anticipos', async () => {
    const ctl = await sesion(['pos.cobro.registrar']);
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', false, 'reembolsoVenta', [
      'p-1',
    ]);
    await esperar(20);
    ctl
      .expectOne((r) => r.url === `${POS}/comprobantes/doc-1`)
      .flush({}, { status: 404, statusText: 'x' });
    await esperar(20);
    expect(capa().textContent).toContain('El reembolso sigue registrado');
    expect(capa().textContent?.toLowerCase()).not.toContain('anticipo');
  });

  it('H12: sin permiso ofrece volver al inicio; sin abrir lo explica', async () => {
    const ctl = await sesion(['ven.venta.crear']);
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl.match(() => true).forEach((r) => r.flush({}, ROTO));
    await asentar(f);
    expect(boton(f.nativeElement, 'Volver al inicio')).toBeTruthy();
  });

  it('H12: sin pos.turno.abrir se explica por qué no se puede abrir', async () => {
    const ctl = await sesion(['pos.corte.realizar']);
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl
      .expectOne(`${POS}/turnos/actual`)
      .flush({ codigo: 'pos.turno.no_abierto' }, { status: 404, statusText: 'x' });
    await asentar(f);
    ctl.expectOne((r) => r.url === `${POS}/cajas`).flush(pagina([]));
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-sin-permiso-de-abrir]')).not.toBeNull();
  });

  it('H12: si no se sabe cuál es el turno propio, no se ofrece cerrar como ajeno', async () => {
    const m = await turnos('falla');
    expect(boton(m.el, 'Cerrar el turno de')).toBeNull();
    q(m.el, '[data-reintentar-mi-turno]')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(m.f);
    expect(boton(m.el, 'Cerrar el turno de Cajero de prueba')).toBeTruthy();
  });
});
