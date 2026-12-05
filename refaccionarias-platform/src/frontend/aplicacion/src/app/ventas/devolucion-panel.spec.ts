import type { TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import type { ComponentFixture } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { Selector } from '@ui/pesados';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { DevolucionPanel } from './devolucion-panel';
import { Documentos } from './documentos';
import { ReembolsosPorVer } from './reembolsos-por-ver';

const porVer = () => TestBed.runInInjectionContext(() => new ReembolsosPorVer());

const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const REEMBOLSOS = `${POS}/reembolsos`;
const CALCULAR = `${VEN}/devoluciones/calcular`;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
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
      almacenId: 'al-1',
    },
  ],
};
const TURNO = { abierto: true, deDiaAnterior: false };
const CALCULO = {
  documentoId: 'doc-1',
  folio: 'A-000123',
  fechaDocumento: '2026-12-02',
  diasTranscurridos: 1,
  plazoDias: 14,
  fueraDePlazo: false,
  lineas: [
    {
      lineaId: 'l-1',
      vendida: 3,
      devueltaAntes: 2,
      devolvible: 1,
      cantidad: 1,
      importe: 117.5,
      base: 101.29,
      impuestos: [],
      destino: 'vendible',
    },
  ],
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
async function ofreceElComprobante(ctl: ReturnType<typeof configurar>) {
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

describe('IT-166 BR-VEN-009 (C7): devolver con reembolso y cerrar sin imprimir', () => {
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

  async function montar(resolucion: 'reembolso' | 'saldoFavor' = 'reembolso') {
    const ctl = configurar([], BANDERAS);
    await conSesion(
      ctl,
      permisos('ven.venta.crear', 'ven.devolucion.registrar', 'pos.cobro.registrar'),
    );
    const f = TestBed.createComponent(DevolucionPanel);
    f.componentRef.setInput('doc', DOC);
    f.detectChanges();
    ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(pagina([{ ...MOTIVO, tipo: 'devolucionVenta' }]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      destinos: { set(v: object): void };
      resolucion: { set(v: string): void };
    };
    c.resolucion.set(resolucion);
    c.destinos.set({ 'l-1': 'vendible' });
    escribir(el.querySelector('[data-devolver]'), '1');
    await asentar(f);
    await esperarMs(300);
    ctl.expectOne(CALCULAR).flush(CALCULO);
    await asentar(f);
    if (resolucion === 'reembolso') {
      ctl
        .expectOne((r) => r.url === PAGOS)
        .flush({ pagos: [{ ...EFECTIVO, reembolsable: 306.24 }], turnoActual: TURNO });
      ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'f-1' }]));
      await asentar(f);
    }
    c.motivoId.set('mo-1');
    await asentar(f);
    const enviar = () => clic(f, '[data-registrar]', el);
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
  const REGISTRADA = {
    id: 'de-1',
    folio: 'D-000001',
    importeDevolucion: 117.5,
    reembolso: 117.5,
    desglose: CALCULO.desglose,
    devueltoTotal: false,
    version: 4,
  };
  const EXITO = { resultado: REGISTRADA };
  const CODIGOS = ['pos.pago.ya_registrado', 'ven.devolucion.ya_registrada'];
  const detalle = (m: Awaited<ReturnType<typeof montar>>) =>
    m.ctl.expectOne((r) => r.url.startsWith(`${VEN}/devoluciones/`));

  it('IT-348 U3 (diseno-interfaz §9): «Se devuelve» se anuncia en una región fija que cambia con cada cálculo', async () => {
    const { ctl, f, el } = await montar('saldoFavor');
    const region = el.querySelector('[data-anuncio-devolucion]')!;
    expect(region.getAttribute('aria-live')).toBe('polite');
    expect(region.textContent).toMatch(/Se devuelve .*117\.50/);
    escribir(el.querySelector('[data-devolver]'), '');
    await asentar(f);
    expect(el.querySelector('[data-anuncio-devolucion]')).toBe(region);
    expect(region.textContent?.trim()).toBe('');
    escribir(el.querySelector('[data-devolver]'), '0.5');
    await asentar(f);
    await esperarMs(300);
    ctl.expectOne(CALCULAR).flush({ ...CALCULO, importeDevolucion: 58.75 });
    await asentar(f);
    expect(el.querySelector('[data-anuncio-devolucion]')).toBe(region);
    expect(region.textContent).toMatch(/Se devuelve .*58\.75/);
  });

  it('primer envío con éxito: al cerrar sin imprimir, Ventas ofrece el comprobante', async () => {
    const m = await montar();
    await m.enviar();
    await responder(m, EXITO);
    expect(anotado()).toEqual(POR_VER);
    m.f.destroy();
    await ofreceElComprobante(m.ctl);
  });

  for (const codigo of CODIGOS)
    it(`primer envío con ${codigo}: queda por ver aunque se cierre antes de leer el detalle`, async () => {
      const m = await montar();
      await m.enviar();
      await responder(m, { codigo }, 409);
      detalle(m);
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

  it('sin dinero de caja (saldo a favor) no hay reembolso que anotar', async () => {
    const m = await montar('saldoFavor');
    await m.enviar();
    m.ctl
      .expectOne((r) => r.method === 'POST' && r.url === `${VEN}/devoluciones`)
      .flush({ ...REGISTRADA, reembolso: 0 });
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
});

describe('IT-350 SPEC-VEN-003 §5.1: almacén de regreso y destinos', () => {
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

  const almacen = (id: string, tipo: string, activo = true) => ({
    id,
    clave: id.toUpperCase(),
    nombre: `Almacén ${id}`,
    tipo,
    activo,
    version: 1,
  });
  const ALMACENES = [
    almacen('al-v', 'vendible'),
    almacen('al-n1', 'noVendible'),
    almacen('al-n2', 'noVendible'),
    almacen('al-baja', 'noVendible', false),
  ];
  const SIN_ALMACEN = {
    codigo: 'ven.almacen.no_definido',
    detalle: [{ campo: 'lineas[0].almacenId', mensaje: 'Sin almacén no vendible.' }],
  };
  const NO_PROCESABLE = { status: 422, statusText: 'x' };

  async function abrir(doc: object = DOC) {
    const ctl = configurar([], BANDERAS);
    await conSesion(
      ctl,
      permisos(
        'ven.venta.crear',
        'ven.devolucion.registrar',
        'pos.cobro.registrar',
        'inv.existencia.consultar',
      ),
    );
    const f = TestBed.createComponent(DevolucionPanel);
    f.componentRef.setInput('doc', doc);
    f.detectChanges();
    ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(pagina([{ ...MOTIVO, tipo: 'devolucionVenta' }]));
    await asentar(f);
    const selector = (etiqueta: string) =>
      f.debugElement
        .queryAll(By.directive(Selector))
        .map((d) => d.componentInstance as Selector<string>)
        .find((s) => s.etiqueta() === etiqueta);
    const elegir = async (etiqueta: string, v: string) => {
      selector(etiqueta)!.valor.set(v);
      await asentar(f);
      await esperarMs(300);
    };
    return { ctl, f, el: f.nativeElement as HTMLElement, selector, elegir };
  }
  const DESTINO = 'Destino de Concepto de prueba uno';
  const ALMACEN = 'Almacén de regreso de Concepto de prueba uno';
  const LINEA = { lineaId: 'l-1', cantidad: 1, destino: 'noVendible' };

  async function hastaPedirAlmacen(resolucion: 'reembolso' | 'saldoFavor') {
    const m = await abrir();
    const c = m.f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      resolucion: { set(v: string): void };
    };
    c.resolucion.set(resolucion);
    c.motivoId.set('mo-1');
    escribir(m.el.querySelector('[data-devolver]'), '1');
    await m.elegir(DESTINO, 'noVendible');
    expect(m.selector(ALMACEN)).toBeUndefined();
    m.ctl.expectOne(CALCULAR).flush(SIN_ALMACEN, NO_PROCESABLE);
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${INV}/almacenes`).flush(pagina(ALMACENES));
    await asentar(m.f);
    return m;
  }

  for (const resolucion of ['reembolso', 'saldoFavor'] as const)
    it(`D-2: al pedirlo el servidor se elige el almacén y viaja en el cálculo y en el envío (${resolucion})`, async () => {
      const m = await hastaPedirAlmacen(resolucion);
      expect(
        m
          .selector(ALMACEN)!
          .opciones()
          .map((o) => o.valor),
      ).toEqual(['al-n1', 'al-n2']);
      expect(await violacionesAxe(m.el)).toEqual([]);
      await m.elegir(ALMACEN, 'al-n2');
      const calculo = m.ctl.expectOne(CALCULAR);
      expect(calculo.request.body.lineas).toEqual([{ ...LINEA, almacenId: 'al-n2' }]);
      calculo.flush(CALCULO);
      await asentar(m.f);
      if (resolucion === 'reembolso') {
        m.ctl.expectOne((r) => r.url === PAGOS).flush({ pagos: [EFECTIVO], turnoActual: TURNO });
        m.ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'f-1' }]));
        await asentar(m.f);
      }
      expect(m.selector(ALMACEN)).toBeDefined();
      await clic(m.f, '[data-registrar]', m.el);
      const envio = m.ctl.expectOne(
        (r) =>
          r.method === 'POST' &&
          r.url === (resolucion === 'reembolso' ? REEMBOLSOS : `${VEN}/devoluciones`),
      );
      expect(envio.request.body.lineas).toEqual([{ ...LINEA, almacenId: 'al-n2' }]);
    });

  it('D-2: al cambiar el destino se olvida el almacén elegido, que era de otro tipo', async () => {
    const m = await hastaPedirAlmacen('saldoFavor');
    await m.elegir(ALMACEN, 'al-n1');
    m.ctl.expectOne(CALCULAR).flush(CALCULO);
    await asentar(m.f);
    await m.elegir(DESTINO, 'vendible');
    expect(m.selector(ALMACEN)).toBeUndefined();
    expect(m.ctl.expectOne(CALCULAR).request.body.lineas).toEqual([
      { ...LINEA, destino: 'vendible' },
    ]);
  });

  it('D-2: si el registro pide otro almacén, el elegido que ya no está activo se descarta', async () => {
    const m = await hastaPedirAlmacen('saldoFavor');
    await m.elegir(ALMACEN, 'al-n1');
    m.ctl.expectOne(CALCULAR).flush(CALCULO);
    await asentar(m.f);
    await clic(m.f, '[data-registrar]', m.el);
    m.ctl
      .expectOne((r) => r.method === 'POST' && r.url === `${VEN}/devoluciones`)
      .flush(SIN_ALMACEN, NO_PROCESABLE);
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === `${INV}/almacenes`)
      .flush(pagina([almacen('al-n1', 'noVendible', false), almacen('al-n2', 'noVendible')]));
    await asentar(m.f);
    expect(m.selector(ALMACEN)!.valor()).toBeNull();
    expect(
      m
        .selector(ALMACEN)!
        .opciones()
        .map((o) => o.valor),
    ).toEqual(['al-n2']);
    await esperarMs(300);
    await asentar(m.f);
    const calculos = m.ctl.match(CALCULAR);
    expect(calculos.at(-1)!.request.body.lineas).toEqual([LINEA]);
  });

  it('D-2: si no se pueden leer los almacenes se dice y se puede reintentar', async () => {
    const m = await abrir();
    escribir(m.el.querySelector('[data-devolver]'), '1');
    await m.elegir(DESTINO, 'noVendible');
    m.ctl.expectOne(CALCULAR).flush(SIN_ALMACEN, NO_PROCESABLE);
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === `${INV}/almacenes`)
      .flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    await clic(m.f, '[data-reintentar-almacenes]', m.el);
    m.ctl.expectOne((r) => r.url === `${INV}/almacenes`).flush(pagina(ALMACENES));
    await asentar(m.f);
    expect(m.selector(ALMACEN)!.opciones()).toHaveLength(2);
  });

  it('D-2 con D-1: un almacén de regreso de otro tipo (422 en la línea) también se puede cambiar', async () => {
    const m = await abrir();
    escribir(m.el.querySelector('[data-devolver]'), '1');
    await m.elegir(DESTINO, 'noVendible');
    m.ctl
      .expectOne(CALCULAR)
      .flush({ ...SIN_ALMACEN, codigo: 'ven.devolucion.destino_no_valido' }, NO_PROCESABLE);
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${INV}/almacenes`).flush(pagina(ALMACENES));
    await asentar(m.f);
    await m.elegir(ALMACEN, 'al-n1');
    expect(m.ctl.expectOne(CALCULAR).request.body.lineas).toEqual([
      { ...LINEA, almacenId: 'al-n1' },
    ]);
  });

  it('D-3: una línea sin almacén (servicio) solo ofrece «No reingresa»', async () => {
    const m = await abrir({ ...DOC, lineas: [{ ...DOC.lineas[0], almacenId: undefined }] });
    expect(
      m
        .selector(DESTINO)!
        .opciones()
        .map((o) => o.valor),
    ).toEqual(['noReingresa']);
  });

  it('D-3: una línea con almacén ofrece los tres destinos', async () => {
    const m = await abrir();
    expect(
      m
        .selector(DESTINO)!
        .opciones()
        .map((o) => o.valor),
    ).toEqual(['vendible', 'noVendible', 'noReingresa']);
  });
});
