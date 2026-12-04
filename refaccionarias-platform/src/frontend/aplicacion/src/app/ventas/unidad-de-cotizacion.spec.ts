import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, capa, conSesion, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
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
const UNIDAD = {
  id: 'un-1',
  identificador: 'ECO-01',
  descripcion: 'Unidad de prueba uno',
  estado: 'activa',
};
const OTRA = { id: 'un-2', identificador: 'ECO-02', descripcion: null, estado: 'activa' };
const COT = {
  id: 'cot-1',
  folio: 'C-000001',
  estado: 'abierta',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  unidadId: 'un-1',
  vigenteHasta: '2999-12-31',
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 140,
  descuentoTotal: 0,
  impuestos: 22.4,
  total: 162.4,
  lineas: [
    {
      id: 'cl-l1',
      conceptoId: 'c-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      unidad: { clave: 'PZA', nombre: 'Pieza' },
      cantidad: 2,
      pendiente: 2,
      descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
      importe: 140,
    },
  ],
  conversiones: [],
  perdida: null,
  creadaPor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  creadaEn: '2026-12-01T09:30:00-06:00',
  version: 3,
};
const CON_UNIDADES = [...PERMISOS_DE_VENTA, 'ven.cotizacion.crear', 'ter.tercero.consultar'];

async function corregir(p = CON_UNIDADES) {
  const ctl = configurarVen();
  Object.defineProperty(TestBed.inject(ActivatedRoute).snapshot, 'queryParamMap', {
    value: convertToParamMap({ editarCotizacion: 'cot-1' }),
    configurable: true,
  });
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
  await asentar(f);
  const calculo = ctl.expectOne(`${VEN}/precios/calcular`);
  const lineaId = (calculo.request.body as { lineas: { lineaId: string }[] }).lineas[0]!.lineaId;
  calculo.flush({
    moneda: 'MXN',
    preciosConImpuesto: false,
    lineas: [
      {
        lineaId,
        conceptoId: 'c-1',
        codigo: 'COD-001',
        nombre: 'Concepto de prueba uno',
        cantidad: 2,
        precioLista: 70,
        precioAplicado: 70,
        descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
        impuestos: [],
        base: 140,
        importe: 140,
        autorizacionesRequeridas: [],
      },
    ],
    totales: { subtotal: 140, descuento: 0, impuestos: [], total: 162.4 },
  });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof corregir>>;

async function responderUnidades(m: M, datos: object[] = [UNIDAD, OTRA]) {
  const q = m.ctl.expectOne((r) => r.url.endsWith('/ter/unidades'));
  expect(q.request.params.get('clienteId')).toBe('cl-1');
  expect(q.request.params.get('estado')).toBe('activa');
  q.flush(pagina(datos));
  await asentar(m.f);
}
const carritoDe = (m: { f: { componentInstance: unknown } }) =>
  (m.f.componentInstance as { carrito: CarritoDeVenta }).carrito;
const selector = (m: M) => m.el.querySelector('[data-unidad] [role="combobox"]') as HTMLElement;
const tecla = (e: HTMLElement, key: string) =>
  e.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
/** Solo con teclado: abre, baja o sube y elige con Enter. */
async function elegir(m: M, ...teclas: string[]) {
  selector(m).focus();
  for (const t of ['ArrowDown', ...teclas, 'Enter']) {
    tecla(selector(m), t);
    await asentar(m.f);
  }
}
async function guardar(m: M) {
  (m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement).click();
  await asentar(m.f);
  return m.ctl.expectOne(`${COT_URL}/cot-1`).request;
}

describe('Unidad del cliente en la cotización (IT-133; FR-VEN-001, BR-AUT-008, SPEC-VEN-002 T9)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('BR-AUT-008: muestra la unidad guardada; sin cambiarla, el PUT no manda `unidadId`', async () => {
    const m = await corregir();
    await responderUnidades(m);
    expect(selector(m).textContent).toContain('ECO-01 · Unidad de prueba uno');
    expect(await violacionesAxe(m.el)).toEqual([]);
    const q = await guardar(m);
    expect(Object.keys(q.body as object)).not.toContain('unidadId');
  });

  it('FR-VEN-001: con teclado se elige otra unidad y viaja `unidadId`', async () => {
    const m = await corregir();
    await responderUnidades(m);
    await elegir(m, 'ArrowDown');
    const q = await guardar(m);
    expect((q.body as { unidadId: string }).unidadId).toBe('un-2');
  });

  it('SPEC-VEN-002 T9: quitar la unidad la manda como `null`', async () => {
    const m = await corregir();
    await responderUnidades(m);
    await elegir(m, 'Home');
    const q = await guardar(m);
    expect((q.body as { unidadId: unknown }).unidadId).toBeNull();
  });

  it('ven.cotizacion.unidad_no_valida: el rechazo sale en el selector y se va al cambiarla', async () => {
    const m = await corregir();
    await responderUnidades(m);
    (m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${COT_URL}/cot-1`)
      .flush({ codigo: 'ven.cotizacion.unidad_no_valida' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    const texto = 'La unidad no existe, está inactiva o no es del cliente.';
    expect(m.el.querySelector('[data-unidad]')?.textContent).toContain(texto);
    await elegir(m, 'ArrowDown');
    expect(m.el.querySelector('[data-unidad]')?.textContent).not.toContain(texto);
  });

  it('una unidad dada de baja se muestra como tal, no vacía', async () => {
    const m = await corregir();
    await responderUnidades(m, [OTRA]);
    m.ctl
      .expectOne((r) => r.url.endsWith('/ter/unidades/un-1'))
      .flush({ ...UNIDAD, estado: 'baja' });
    await asentar(m.f);
    expect(selector(m).textContent).toContain('(dada de baja)');
  });

  it('sin `ter.tercero.consultar` no hay selector ni consulta, y la unidad guardada no se toca', async () => {
    const m = await corregir([...PERMISOS_DE_VENTA, 'ven.cotizacion.crear']);
    expect(m.el.querySelector('[data-unidad]')).toBeNull();
    m.ctl.expectNone((r) => r.url.includes('/ter/unidades'));
    const q = await guardar(m);
    expect(Object.keys(q.body as object)).not.toContain('unidadId');
  });

  it('FR-VEN-001: una cotización nueva lleva la unidad elegida', async () => {
    const ctl = configurarVen();
    await conSesion(ctl, permisos(...CON_UNIDADES));
    const f = TestBed.createComponent(VentaMostrador);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    const m = { f, ctl, el: f.nativeElement as HTMLElement };
    const carrito = carritoDe(m);
    carrito.agregar({ conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Concepto de prueba uno' });
    carrito.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    await asentar(f);
    responderCalculos(ctl);
    await asentar(f);
    await responderUnidades(m);
    await elegir(m, 'ArrowDown');
    (m.el.querySelector('[data-guardar-cotizacion]') as HTMLButtonElement).click();
    await asentar(f);
    const q = ctl.expectOne(COT_URL);
    expect((q.request.body as { unidadId: string }).unidadId).toBe('un-1');
  });

  it('SPEC-VEN-002 T9: al cambiar de cliente la unidad del anterior se quita', async () => {
    const m = await corregir();
    await responderUnidades(m);
    carritoDe(m).fijarCliente({ id: 'cl-2', nombre: 'Otro cliente de prueba' });
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    m.ctl.expectOne((r) => r.params.get('clienteId') === 'cl-2').flush(pagina([]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-unidades]')).not.toBeNull();
    const q = await guardar(m);
    expect(q.body).toMatchObject({ clienteId: 'cl-2', unidadId: null });
  });

  it('el detalle de la cotización dice qué unidad es', async () => {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('ven.cotizacion.crear', 'ter.tercero.consultar'));
    const f = TestBed.createComponent(Cotizaciones);
    f.detectChanges();
    ctl.expectOne((r) => r.url === COT_URL).flush(pagina([{ ...COT, lineas: undefined }]));
    await asentar(f);
    (f.componentInstance as unknown as { ver(x: object): void }).ver(COT);
    await asentar(f);
    ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(f);
    ctl.expectOne((r) => r.url.endsWith('/ter/unidades/un-1')).flush(UNIDAD);
    await asentar(f);
    expect(capa().querySelector('[data-unidad-detalle]')?.textContent).toContain('ECO-01');
  });
});
