import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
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
