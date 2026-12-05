import type { TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { SuperposicionServicio } from '@ui';
import {
  API,
  asentar,
  boton,
  capa,
  configurar,
  conSesion,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { CancelacionPanel } from './cancelacion-panel';
import { Documentos } from './documentos';
import { ReembolsosPorVer } from './reembolsos-por-ver';

const porVer = () => TestBed.runInInjectionContext(() => new ReembolsosPorVer());

const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const REEMBOLSOS = `${POS}/reembolsos`;
const CANCELAR = `${VEN}/documentos/doc-1/cancelar`;
const BANDERAS = { banderas: { venPos: true, devoluciones: true, anticipos: true } };
const MOTIVO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  tipo: 'cancelacionVenta',
  activo: true,
};
const EFECTIVO = {
  pagoId: 'pg-1',
  formaPagoId: 'f-1',
  descripcion: 'Efectivo',
  importe: 306.24,
  cambio: 0,
  reembolsado: 100,
  reembolsable: 206.24,
};
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  moneda: 'MXN',
  total: 306.24,
  saldoPorPagar: 0,
  version: 3,
  lineas: [
    {
      id: 'l-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      cantidad: 3,
      cantidadDevuelta: 2,
      importe: 306.24,
    },
  ],
};
const TURNO = { abierto: true, deDiaAnterior: false };
const CANCELADA = {
  cancelacionId: 'ca-1',
  documentoId: 'doc-1',
  folio: 'A-000123',
  estado: 'cancelado',
  importeCancelado: 306.24,
  version: 4,
};
const SIN_RED = { status: 0, statusText: 'x' };
const clic = async (f: ComponentFixture<unknown>, selector: string, raiz: Element) => {
  (raiz.querySelector(selector) as HTMLButtonElement).click();
  await asentar(f);
};
const anotado = () => porVer().de('doc-1');
const POR_VER = { documentoId: 'doc-1', abierto: false, pagoIds: expect.any(Array) };
/** Los `pagoId` que salieron en el envío: su comprobante tiene que pedir exactamente esos (CP_POS_57). */
let enviados: string[] = [];
const anotarEnvio = (q: TestRequest) => {
  enviados = (q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos.map(
    (r) => r.pagoId,
  );
  return q;
};

/** El detalle del mismo documento en Ventas: ofrece el comprobante, como original, sin cobrar ni reembolsar. */
async function abrirDetalle(ctl: ReturnType<typeof configurar>) {
  const f = TestBed.createComponent(Documentos);
  f.detectChanges();
  const fila = {
    ...DOC,
    saldoPorPagar: 0,
    aCredito: false,
    creadoEn: '2026-12-02T09:30:00-06:00',
  };
  ctl.expectOne(`${VEN}/documentos?pagina=1&tamano=50`).flush(pagina([fila]));
  await asentar(f);
  boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')?.click();
  await asentar(f);
  const detalle = {
    ...fila,
    subtotal: 264,
    descuentoTotal: 0,
    impuestos: 42.24,
    importeACredito: 0,
    preciosConImpuesto: false,
    lineas: [],
  };
  ctl.expectOne(`${VEN}/documentos/doc-1`).flush(detalle);
  await asentar(f);
  return f;
}

async function ofreceElComprobante(ctl: ReturnType<typeof configurar>) {
  const f = await abrirDetalle(ctl);
  await clic(f, '[data-ver-comprobante-reembolso]', capa());
  const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
  expect(q.request.method).toBe('GET');
  expect(q.request.params.get('copia')).toBe('false');
  expect(enviados.length).toBeGreaterThan(0);
  expect(q.request.params.getAll('reembolso')).toEqual(enviados);
  ctl.expectNone((r) => r.method !== 'GET');
  q.flush({}, { status: 404, statusText: 'x' });
  await asentar(f);
}

/** Sin espacio para anotar en el diario de dinero. */
function sinEspacioEnElDiario() {
  const original = Storage.prototype.setItem;
  return vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
    this: Storage,
    clave: string,
    valor: string,
  ) {
    if (clave === 'ven.diario-de-dinero') throw new DOMException('lleno', 'QuotaExceededError');
    original.call(this, clave, valor);
  });
}

describe('IT-166 BR-VEN-009 (C7): cancelar con reembolso y cerrar sin imprimir', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function montar(pagos: object[] = [EFECTIVO]) {
    const ctl = configurar([], BANDERAS);
    await conSesion(ctl, permisos('ven.venta.crear', 'ven.venta.cancelar', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(CancelacionPanel);
    f.componentRef.setInput('doc', { ...DOC, lineas: [] });
    f.detectChanges();
    ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([MOTIVO]));
    await asentar(f);
    ctl.expectOne((r) => r.url === PAGOS).flush({ pagos, turnoActual: TURNO });
    ctl
      .expectOne((r) => r.url === FORMAS_URL)
      .flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
    await asentar(f);
    (f.componentInstance as unknown as { motivoId: { set(v: string): void } }).motivoId.set('mo-1');
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const enviar = () => clic(f, '[data-cancelar-venta]', el);
    return { f, el, ctl, enviar };
  }
  const responder = async (m: Awaited<ReturnType<typeof montar>>, cuerpo: object, status = 200) => {
    anotarEnvio(m.ctl.expectOne(REEMBOLSOS)).flush(cuerpo, { status, statusText: 'x' });
    await asentar(m.f);
  };
  const perder = async (m: Awaited<ReturnType<typeof montar>>) => {
    anotarEnvio(m.ctl.expectOne(REEMBOLSOS)).error(new ProgressEvent('error'), SIN_RED);
    await asentar(m.f);
  };
  const EXITO = { resultado: { ...CANCELADA, reembolsado: 206.24 } };
  const CODIGOS = ['pos.pago.ya_registrado', 'ven.cancelacion.ya_registrada'];

  it('primer envío con éxito: al cerrar sin imprimir, Ventas ofrece el comprobante', async () => {
    const m = await montar();
    await m.enviar();
    await responder(m, EXITO);
    expect(anotado()).toEqual(POR_VER);
    m.f.destroy();
    await ofreceElComprobante(m.ctl);
  });

  it('impreso desde el resultado: lo siguiente desde Ventas es copia', async () => {
    const m = await montar();
    await m.enviar();
    await responder(m, EXITO);
    await clic(m.f, '[data-imprimir-reembolso]', m.el);
    const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
    expect(q.request.params.getAll('reembolso')).toEqual(enviados);
    expect(anotado()).toEqual({ ...POR_VER, abierto: true });
  });

  for (const codigo of CODIGOS)
    it(`primer envío con ${codigo}: queda por ver`, async () => {
      const m = await montar();
      await m.enviar();
      await responder(m, { codigo }, 409);
      expect(anotado()).toEqual(POR_VER);
      m.f.destroy();
      await ofreceElComprobante(m.ctl);
    });

  it('sin respuesta no se anota nada; si la consulta dice que no existe, tampoco', async () => {
    const m = await montar();
    await m.enviar();
    await perder(m);
    expect(anotado()).toBeUndefined();
    await clic(m.f, '[data-consultar]', m.el);
    m.ctl
      .expectOne((r) => r.url.startsWith(`${POS}/pagos/`))
      .flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(anotado()).toBeUndefined();
  });

  for (const [nombre, cuerpo, status] of [
    ['éxito', EXITO, 200],
    ...CODIGOS.map((codigo) => [codigo, { codigo }, 409] as const),
  ] as const)
    it(`reintento que contesta ${nombre}: queda por ver`, async () => {
      const m = await montar();
      await m.enviar();
      await perder(m);
      await clic(m.f, '[data-reintentar]', m.el);
      await responder(m, cuerpo, status);
      expect(anotado()).toEqual(POR_VER);
    });

  it('rechazo definitivo: no se anota', async () => {
    const m = await montar();
    await m.enviar();
    await responder(m, { codigo: 'BR-POS-001' }, 422);
    expect(anotado()).toBeUndefined();
  });

  it('sin dinero de caja no hay reembolso que anotar', async () => {
    const m = await montar([]);
    await m.enviar();
    m.ctl.expectOne(CANCELAR).flush(CANCELADA);
    await asentar(m.f);
    expect(anotado()).toBeUndefined();
  });

  it('sin diario no sale el envío y no se anota', async () => {
    const m = await montar();
    sinEspacioEnElDiario();
    await m.enviar();
    m.ctl.expectNone(REEMBOLSOS);
    expect(anotado()).toBeUndefined();
  });

  it('sin sesión no sale el envío y no se anota', async () => {
    const m = await montar();
    vi.spyOn(TestBed.inject(SesionServicio), 'usuario').mockReturnValue(null);
    await m.enviar();
    m.ctl.expectNone(REEMBOLSOS);
    expect(anotado()).toBeUndefined();
  });

  it('cerrado mientras envía: se anota solo cuando llega la confirmación', async () => {
    const m = await montar();
    await m.enviar();
    const envio = anotarEnvio(m.ctl.expectOne(REEMBOLSOS));
    m.f.destroy();
    expect(anotado()).toBeUndefined();
    envio.flush(EXITO);
    await new Promise((r) => setTimeout(r));
    expect(anotado()).toEqual(POR_VER);
    await ofreceElComprobante(m.ctl);
  });

  /** Cierra la sesión de la primera persona y abre la de otra. */
  async function entraOtraPersona(m: Awaited<ReturnType<typeof montar>>) {
    const p = TestBed.inject(SesionServicio).iniciar('beto', 'secreta-456');
    m.ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    responderPermisos(m.ctl, permisos('ven.venta.crear', 'pos.cobro.registrar'));
    await asentar(m.f);
  }
  async function cierraSesion(m: Awaited<ReturnType<typeof montar>>) {
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    m.f.destroy();
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    TestBed.tick();
  }
  const sinBoton = async (m: Awaited<ReturnType<typeof montar>>) => {
    await abrirDetalle(m.ctl);
    expect(capa().querySelector('app-documento-detalle')).not.toBeNull();
    expect(capa().querySelector('[data-ver-comprobante-reembolso]')).toBeNull();
  };

  it('BR-CORE-002: lo anotado por una sesión no lo ve quien entra después', async () => {
    const m = await montar();
    await m.enviar();
    await responder(m, EXITO);
    expect(anotado()).toEqual(POR_VER);
    await cierraSesion(m);
    await entraOtraPersona(m);
    expect(anotado()).toBeUndefined();
    await sinBoton(m);
  });

  for (const cuando of ['antes', 'después'] as const)
    it(`BR-CORE-002: una respuesta que llega tras cerrar, ${cuando} de que entre otra persona, no se anota`, async () => {
      const m = await montar();
      await m.enviar();
      const envio = anotarEnvio(m.ctl.expectOne(REEMBOLSOS));
      await cierraSesion(m);
      const llega = async () => {
        envio.flush(EXITO);
        await new Promise((r) => setTimeout(r));
      };
      if (cuando === 'antes') await llega();
      await entraOtraPersona(m);
      if (cuando === 'después') await llega();
      expect(anotado()).toBeUndefined();
      await sinBoton(m);
    });

  for (const [nombre, interrumpe, vuelve] of [
    ['bloquear la pantalla', 'bloquear', 'desbloquear'],
    ['volver a autenticarse', 'vencer', 'reautenticar'],
  ] as const)
    it(`C7: ${nombre} con la misma persona conserva lo anotado`, async () => {
      const m = await montar();
      await m.enviar();
      await responder(m, EXITO);
      const sesion = TestBed.inject(SesionServicio);
      sesion[interrumpe]();
      await asentar(m.f);
      expect(anotado()).toEqual(POR_VER);
      const p = sesion[vuelve]('secreta-123');
      m.ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
      await p;
      responderPermisos(m.ctl, permisos('ven.venta.crear', 'pos.cobro.registrar'));
      m.ctl
        .match((r) => r.method === 'DELETE')
        .forEach((q) => q.flush(null, { status: 204, statusText: 'x' }));
      await asentar(m.f);
      expect(anotado()).toEqual(POR_VER);
      m.f.destroy();
      await ofreceElComprobante(m.ctl);
    });
});
