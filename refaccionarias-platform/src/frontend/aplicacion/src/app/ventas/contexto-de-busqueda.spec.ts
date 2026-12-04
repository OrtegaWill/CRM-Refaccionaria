import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { SesionServicio } from '@nucleo';
import { CapturaServicio } from '@nucleo/captura/captura.servicio';
import { EntradaDeTicket } from '@nucleo/ventas';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, capa, conSesion, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  CON_VEN_POS,
  CON_VEN_POS_SOLO,
  PERMISOS_DE_VENTA,
  POS,
  TURNO_ABIERTO,
  VEN,
  configurarVen,
  responderCalculos,
} from '../../pruebas/ven';
import type { CarritoDeVenta } from './carrito';
import { Cotizaciones } from './cotizaciones';
import { VentaMostrador } from './venta-mostrador';

const COT_URL = `${VEN}/cotizaciones`;
const CON_COTIZAR = [...PERMISOS_DE_VENTA, 'ven.cotizacion.crear'];
const CONTEXTO = { tipo: 'prueba.tipo', id: 'id-1', texto: 'Contexto de prueba' };
const A = { conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Concepto de prueba uno' };
const B = { conceptoId: 'c-2', codigo: 'COD-002', nombre: 'Concepto de prueba dos' };
const COT = {
  id: 'cot-1',
  folio: 'C-000001',
  estado: 'abierta',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  contextoDeBusqueda: CONTEXTO,
  vigenteHasta: '2999-12-31',
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 100,
  descuentoTotal: 0,
  impuestos: 16,
  total: 116,
  lineas: [
    {
      id: 'cl-l1',
      conceptoId: 'c-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      unidad: { clave: 'PZA', nombre: 'Pieza' },
      cantidad: 1,
      pendiente: 1,
      descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
      importe: 100,
    },
  ],
  conversiones: [],
  perdida: null,
  creadaPor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  creadaEn: '2026-12-01T09:30:00-06:00',
  version: 3,
};

interface Opciones {
  readonly entrada?: boolean;
  readonly parametros?: Record<string, string>;
  readonly banderas?: typeof CON_VEN_POS | typeof CON_VEN_POS_SOLO;
  readonly permisos?: string[];
}

async function montar(o: Opciones = {}) {
  const ctl = configurarVen([], o.banderas ?? CON_VEN_POS);
  if (o.parametros)
    Object.defineProperty(TestBed.inject(ActivatedRoute).snapshot, 'queryParamMap', {
      value: convertToParamMap(o.parametros),
      configurable: true,
    });
  await conSesion(ctl, permisos(...(o.permisos ?? CON_COTIZAR)));
  const entrada = TestBed.inject(EntradaDeTicket);
  if (o.entrada !== false) {
    entrada.agregar(A, CONTEXTO);
    entrada.agregar(B, null);
    entrada.agregar(A, null);
  }
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const carrito = (f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
  const m = { f, ctl, el, carrito, entrada };
  await calcular(m);
  return m;
}
type M = Awaited<ReturnType<typeof montar>>;

async function calcular(m: Pick<M, 'f' | 'ctl'>) {
  const q = responderCalculos(m.ctl);
  await asentar(m.f);
  return q;
}
const pulsarBoton = async (m: M, selector: string) => {
  (m.el.querySelector(selector) as HTMLButtonElement).click();
  await asentar(m.f);
};
const texto = (m: M) => m.el.querySelector('[data-contexto-de-busqueda]')?.textContent;

describe('Contexto de la búsqueda en la venta (IT-208; SPEC-VEN-002 §14.5)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('CP-VEN-54: la entrada arma el ticket, se vacía, se ve el texto y viaja al crear la cotización', async () => {
    const m = await montar();
    expect(m.carrito.lineas().map((l) => [l.conceptoId, l.cantidad])).toEqual([
      ['c-1', 2],
      ['c-2', 1],
    ]);
    expect(m.entrada.hay()).toBe(false);
    expect(texto(m)).toContain('Contexto de prueba');
    m.carrito.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    await asentar(m.f);
    const calculos = await calcular(m);
    for (const q of calculos) expect(JSON.stringify(q.request.body)).not.toContain('contexto');
    expect(await violacionesAxe(m.el)).toEqual([]);
    await pulsarBoton(m, '[data-guardar-cotizacion]');
    const q = m.ctl.expectOne(COT_URL).request;
    expect((q.body as { contextoDeBusqueda: unknown }).contextoDeBusqueda).toEqual({
      tipo: 'prueba.tipo',
      id: 'id-1',
      texto: 'Contexto de prueba',
    });
  });

  it('SPEC-VEN-002 §14.8-8: la confirmación de la venta no lleva el contexto', async () => {
    const m = await montar();
    await pulsarBoton(m, '[data-pendiente]');
    const q = m.ctl.expectOne(`${VEN}/documentos`);
    expect(JSON.stringify(q.request.body)).not.toContain('contexto');
  });

  it.each(['recuperar', 'cotizacion', 'editarCotizacion'])(
    'con `%s` en la dirección la entrada no se toma y se conserva',
    async (nombre) => {
      const ctl = configurarVen();
      Object.defineProperty(TestBed.inject(ActivatedRoute).snapshot, 'queryParamMap', {
        value: convertToParamMap({ [nombre]: 'x-1' }),
        configurable: true,
      });
      await conSesion(ctl, permisos(...CON_COTIZAR));
      const entrada = TestBed.inject(EntradaDeTicket);
      entrada.agregar(A, CONTEXTO);
      const f = TestBed.createComponent(VentaMostrador);
      f.detectChanges();
      ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
      await asentar(f);
      ctl
        .match((r) => r.url.includes('x-1'))
        .forEach((q) => q.flush({}, { status: 404, statusText: 'x' }));
      await asentar(f);
      expect(entrada.lineas()).toHaveLength(1);
      ctl.expectNone(`${VEN}/precios/calcular`);
    },
  );

  it.each([
    ['la bandera `cotizaciones` apagada', { banderas: CON_VEN_POS_SOLO }],
    ['sin el permiso de cotizar', { permisos: PERMISOS_DE_VENTA }],
  ])('con %s nada cambia: ni ticket ni texto', async (_c, o) => {
    const m = await montar(o);
    expect(m.carrito.lineas()).toEqual([]);
    expect(texto(m)).toBeUndefined();
  });

  it('el cierre de sesión pregunta con la entrada llena, y al salir se borra', async () => {
    const m = await montar({ entrada: false });
    const captura = TestBed.inject(CapturaServicio);
    expect(captura.hay()).toBe(false);
    m.entrada.agregar(A, CONTEXTO);
    expect(captura.hay()).toBe(true);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    expect(captura.hay()).toBe(false);
  });

  it('al corregir, el PUT no manda el campo si no cambió; el texto guardado se ve', async () => {
    const m = await montar({ entrada: false, parametros: { editarCotizacion: 'cot-1' } });
    m.ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(m.f);
    await calcular(m);
    expect(texto(m)).toContain('Contexto de prueba');
    await pulsarBoton(m, '[data-guardar-cotizacion]');
    const q = m.ctl.expectOne(`${COT_URL}/cot-1`).request;
    expect(q.method).toBe('PUT');
    expect(Object.keys(q.body as object)).not.toContain('contextoDeBusqueda');
  });

  it('en espera: pide confirmación y avisa que el contexto no se guarda; cancelar no llama al servidor', async () => {
    const m = await montar();
    await pulsarBoton(m, '[data-espera]');
    expect(capa().textContent).toContain('no guarda el contexto');
    expect(await violacionesAxe(capa())).toEqual([]);
    boton(capa(), 'Cancelar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${POS}/ventas-espera`);
    expect(texto(m)).toContain('Contexto de prueba');
    await pulsarBoton(m, '[data-espera]');
    boton(capa(), 'Dejar en espera')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${POS}/ventas-espera`);
    expect(JSON.stringify(q.request.body)).not.toContain('contexto');
  });

  it('el detalle de la cotización muestra el texto guardado', async () => {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('ven.cotizacion.crear'));
    const f = TestBed.createComponent(Cotizaciones);
    f.detectChanges();
    ctl.expectOne((r) => r.url === COT_URL).flush(pagina([{ ...COT, lineas: undefined }]));
    await asentar(f);
    (f.componentInstance as unknown as { ver(x: object): void }).ver(COT);
    await asentar(f);
    ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(f);
    expect(capa().querySelector('[data-contexto-detalle]')?.textContent).toContain(
      'Contexto de prueba',
    );
  });
});
