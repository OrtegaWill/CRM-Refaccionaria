import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  conSesion,
  escribir,
  esperarPeticion,
  limpiar,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { HttpTestingController } from '@angular/common/http/testing';
import {
  CON_VEN_POS,
  PERMISOS_DE_VENTA,
  TURNO_ABIERTO,
  POS,
  configurarVen,
  pulsar,
  responderCalculos,
} from '../../pruebas/ven';
import { CarritoDeVenta } from './carrito';
import { VentaMostrador } from './venta-mostrador';

/**
 * Diseño 2026-12 (prototipo): la cantidad se cambia con «−» y «+» además de escribirla, «Consultar precio» y «Cancelar venta»
 * están en la cuadrícula de acciones y, en el celular, el ticket se abre desde una barra.
 */
async function montar() {
  const ctl = configurarVen();
  await conSesion(ctl, permisos(...PERMISOS_DE_VENTA));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;

async function escanear(m: M, codigo: string): Promise<void> {
  const campo = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
  escribir(campo, codigo);
  pulsar('Enter', campo);
  await asentar(m.f);
  responderCalculos(m.ctl);
  await asentar(m.f);
}

const cantidad = (m: M) =>
  (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito.lineas()[0]?.cantidad;
const campoCantidad = (m: M) =>
  m.el.querySelector('[data-linea] ui-campo input') as HTMLInputElement;
const boton = (m: M, sel: string) => m.el.querySelector(sel) as HTMLButtonElement;

describe('Venta de mostrador, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('«+» suma uno y «−» resta uno; con una unidad «−» está apagado (para quitar está «Quitar»)', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    expect(cantidad(m)).toBe(1);
    expect(boton(m, '[data-menos]').disabled).toBe(true);
    boton(m, '[data-mas]').click();
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(cantidad(m)).toBe(2);
    expect(campoCantidad(m).value).toBe('2');
    expect(boton(m, '[data-menos]').disabled).toBe(false);
    boton(m, '[data-menos]').click();
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(cantidad(m)).toBe(1);
    expect(m.el.querySelector('[data-quitar]')).not.toBeNull();
    expect(m.el.querySelector('[data-ajuste]')).not.toBeNull();
  });

  it('con decimales suma con la utilidad decimal: 0.1 + 1 es 1.1 y no 1.1000000000000001', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    escribir(campoCantidad(m), '0.1');
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    boton(m, '[data-mas]').click();
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(cantidad(m)).toBe(1.1);
  });

  it('la cantidad se sigue escribiendo directo y «1,5» se rechaza igual que antes', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    escribir(campoCantidad(m), '1,5');
    await asentar(m.f);
    expect(cantidad(m)).toBe(1);
    expect(m.el.querySelector('[data-linea] [role="alert"]')).not.toBeNull();
  });

  it('«Consultar precio» y «Cancelar venta» están en las acciones del ticket', async () => {
    const m = await montar();
    const acciones = m.el.querySelector('.secundarias') as HTMLElement;
    expect(acciones.querySelector('[data-consultar-precio]')?.textContent).toContain('F4');
    expect(acciones.querySelector('[data-cancelar-venta]')).not.toBeNull();
    expect(boton(m, '[data-cancelar-venta]').disabled).toBe(true);
    await escanear(m, 'COD-001');
    expect(boton(m, '[data-cancelar-venta]').disabled).toBe(false);
  });

  it('la barra del ticket dice cuántos productos lleva y abre el ticket', async () => {
    const m = await montar();
    const barra = boton(m, '[data-barra-ticket]');
    expect(barra.textContent).toContain('Ticket vacío');
    await escanear(m, 'COD-001');
    await escanear(m, 'COD-002');
    expect(barra.textContent).toContain('2 productos');
    expect(barra.getAttribute('aria-expanded')).toBe('false');
    barra.click();
    await asentar(m.f);
    expect(m.el.querySelector('aside.ticket')?.classList).toContain('abierto');
    boton(m, '[data-cerrar-ticket]').click();
    await asentar(m.f);
    expect(m.el.querySelector('aside.ticket')?.classList).not.toContain('abierto');
  });

  it('varios doble clic seguidos sobre un resultado lo agregan una sola vez', async () => {
    const m = await montar();
    const campo = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(campo, 'Concepto de prueba dos');
    await new Promise((r) => setTimeout(r, 300)); // la búsqueda espera 250 ms
    await asentar(m.f);
    const fila = m.el.querySelector('[data-resultado] td code') as HTMLElement;
    expect(fila).not.toBeNull();
    // Dos doble clic antes de que la pantalla se vuelva a pintar, y el cuarto clic (detail 4).
    fila.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, detail: 2 }));
    fila.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, detail: 2 }));
    fila.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, detail: 4 }));
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    const carrito = (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
    expect(carrito.lineas()).toHaveLength(1);
    expect(carrito.lineas()[0].cantidad).toBe(1);
  });

  it('pasa axe con líneas en el ticket', async () => {
    const m = await montar();
    await escanear(m, 'COD-001');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

/** Diseño 2026-12: al abrir, la tabla trae los 20 más vendidos; se recorre con ↑↓ y Enter agrega la fila marcada. */
describe('Venta de mostrador, más vendidos al abrir', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  async function responderContexto(ctl: HttpTestingController): Promise<void> {
    (await esperarPeticion(ctl, `${API}/core/sesiones/contexto`)).flush({
      empresa: { id: 'e-1', nombre: 'Empresa de prueba' },
      sucursal: {
        id: 's-1',
        codigo: 'S1',
        nombre: 'Sucursal de prueba',
        zonaHoraria: 'America/Mexico_City',
      },
    });
  }

  async function montarConMasVendidos(extra: string[] = ['rep.ventas.consultar']) {
    const ctl = configurarVen([], { banderas: { ...CON_VEN_POS.banderas, rep: true } });
    await conSesion(ctl, permisos(...PERMISOS_DE_VENTA, ...extra));
    const f = TestBed.createComponent(VentaMostrador);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  const filasDeReporte = [
    {
      conceptoId: 'c-3',
      codigo: 'COD-003',
      descripcion: 'Concepto de prueba tres',
      cantidadNeta: 40,
    },
    {
      conceptoId: 'c-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      cantidadNeta: 25,
    },
    {
      conceptoId: 'c-2',
      codigo: 'COD-002',
      descripcion: 'Concepto de prueba dos',
      cantidadNeta: 9,
    },
  ];

  async function responderMasVendidos(m: { f: M['f']; ctl: HttpTestingController }) {
    await responderContexto(m.ctl);
    let r = m.ctl.match((x) => x.url === `${API}/rep/mas-vendidos`)[0];
    for (let i = 0; !r && i < 400; i++) {
      await new Promise<void>((ok) => setTimeout(ok, 5));
      r = m.ctl.match((x) => x.url === `${API}/rep/mas-vendidos`)[0];
    }
    expect(r).toBeDefined();
    r.flush({
      reporte: 'mas-vendidos',
      datos: filasDeReporte,
      columnas: [],
      totales: {},
      avisos: [],
      pagina: 1,
      tamano: 20,
      total: 3,
    });
    await asentar(m.f);
    return r;
  }

  const filas = (el: HTMLElement) =>
    [...el.querySelectorAll('[data-resultado]')].map((x) => x.getAttribute('data-resultado'));

  it('pide los 20 más vendidos por cantidad de los últimos 90 días y los muestra con la primera fila marcada', async () => {
    const m = await montarConMasVendidos();
    const r = await responderMasVendidos(m);
    expect(r.request.params.get('por')).toBe('cantidad');
    expect(r.request.params.get('tamano')).toBe('20');
    const desde = r.request.params.get('desde')!;
    const hasta = r.request.params.get('hasta')!;
    expect((Date.parse(hasta) - Date.parse(desde)) / 86_400_000).toBe(89);
    expect(filas(m.el)).toEqual(['c-3', 'c-1', 'c-2']);
    expect(m.el.querySelector('[data-mas-vendidos]')?.textContent).toContain('90 días');
    expect(m.el.querySelector('tr.marcada')?.getAttribute('data-resultado')).toBe('c-3');
  });

  it('DEC-320 h: ↓ mueve la marca, pero Enter con la búsqueda vacía no agrega nada; la tabla sigue en los más vendidos', async () => {
    const m = await montarConMasVendidos();
    await responderMasVendidos(m);
    const campo = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    pulsar('ArrowDown', campo);
    await asentar(m.f);
    expect(m.el.querySelector('tr.marcada')?.getAttribute('data-resultado')).toBe('c-1');
    expect(m.el.querySelector('[data-marcada-anunciada]')?.textContent).toContain(
      'Doble clic o Agregar lo agrega',
    );
    expect(m.el.querySelector('[data-pista-resultados]')?.textContent).not.toContain('Enter');
    pulsar('Enter', campo);
    await asentar(m.f);
    m.ctl.expectNone(() => true);
    const carrito = (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
    expect(carrito.lineas()).toEqual([]);
    expect(filas(m.el)).toEqual(['c-3', 'c-1', 'c-2']);
    expect(m.el.querySelector('tr.marcada')?.getAttribute('data-resultado')).toBe('c-1');
  });

  it('al escribir se buscan otros productos y al borrar vuelven los más vendidos', async () => {
    const m = await montarConMasVendidos();
    await responderMasVendidos(m);
    const campo = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(campo, 'cinco');
    await new Promise((r) => setTimeout(r, 300));
    await asentar(m.f);
    expect(filas(m.el)).toEqual(['c-5']);
    expect(m.el.querySelector('[data-mas-vendidos]')).toBeNull();
    escribir(campo, '');
    await new Promise((r) => setTimeout(r, 300));
    await asentar(m.f);
    expect(filas(m.el)).toEqual(['c-3', 'c-1', 'c-2']);
  });

  it('el botón Agregar se ve en cada fila, sin pasar el ratón', async () => {
    const m = await montarConMasVendidos();
    await responderMasVendidos(m);
    const b = m.el.querySelectorAll<HTMLButtonElement>('.tabla-resultados .accion button');
    expect(b).toHaveLength(3);
    b.forEach((x) => expect(getComputedStyle(x).opacity).not.toBe('0'));
  });

  it('con el dedo, tocar o agregar una fila no manda el foco a la búsqueda (no abre el teclado del celular)', async () => {
    const m = await montarConMasVendidos();
    await responderMasVendidos(m);
    const campo = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    campo.blur();
    const marco = m.el.querySelector('.desplaza-resultados') as HTMLElement;
    const celda = m.el.querySelector(
      '[data-resultado="c-1"] td.descripcion-resultado',
    ) as HTMLElement;
    const toque = () =>
      marco.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, pointerType: 'touch' }));
    toque();
    celda.click();
    await asentar(m.f);
    expect(m.el.querySelector('tr.marcada')?.getAttribute('data-resultado')).toBe('c-1');
    expect(document.activeElement).not.toBe(campo);
    toque();
    (m.el.querySelector('[data-resultado="c-1"] .accion button') as HTMLButtonElement).click();
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    const carrito = (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito;
    expect(carrito.lineas().map((l) => l.conceptoId)).toEqual(['c-1']);
    expect(document.activeElement).not.toBe(campo);
    expect(m.el.querySelector('tr.marcada')?.getAttribute('data-resultado')).toBe('c-1');
  });

  it('con el ratón, tocar una fila la marca y deja el foco en la búsqueda para seguir con el teclado', async () => {
    const m = await montarConMasVendidos();
    await responderMasVendidos(m);
    const campo = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    const marco = m.el.querySelector('.desplaza-resultados') as HTMLElement;
    marco.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, pointerType: 'mouse' }));
    (m.el.querySelector('[data-resultado="c-2"] td.descripcion-resultado') as HTMLElement).click();
    await asentar(m.f);
    expect(m.el.querySelector('tr.marcada')?.getAttribute('data-resultado')).toBe('c-2');
    expect(document.activeElement).toBe(campo);
  });

  it('sin permiso de reportes de ventas no pide nada y la tabla queda vacía', async () => {
    const m = await montarConMasVendidos([]);
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url.includes('/rep/'));
    expect(filas(m.el)).toEqual([]);
  });
});
