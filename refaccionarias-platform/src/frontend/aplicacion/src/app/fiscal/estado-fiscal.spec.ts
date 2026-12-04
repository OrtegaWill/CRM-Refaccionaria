import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AtajosServicio } from '@nucleo';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, capa, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { pulsar } from '../../pruebas/ven';
import { EstadoFiscal } from './estado-fiscal';

const F = `${API}/fis`;
const TODOS = ['fis.factura.emitir', 'fis.comprobante.consultar', 'ven.venta.crear'];
const facturable = signal(true);

@Component({
  imports: [EstadoFiscal],
  template: `<app-estado-fiscal documentoId="d-1" [facturable]="facturable()" />`,
})
class Anfitrion {
  readonly facturable = facturable;
}

@Component({ template: `<button type="button">Otro</button>` })
class OtroDialogo {}

async function montar(p: readonly string[] = TODOS, fis = true) {
  const ctl = configurar([], { banderas: { fis } });
  await conSesion(ctl, permisos(...p));
  // El botón vive hoy en un panel o diálogo (cobro y detalle del documento).
  const f = TestBed.createComponent(OtroDialogo);
  const superposicion = TestBed.inject(SuperposicionServicio);
  superposicion.abrirDialogo(Anfitrion, { titulo: 'Venta' });
  await asentar(f);
  const estado = async (cuerpo: object = { documentoId: 'd-1', amparado: false }) => {
    ctl.expectOne(`${F}/documentos/d-1`).flush(cuerpo);
    await asentar(f);
  };
  return { f, ctl, superposicion, estado };
}
type M = Awaited<ReturnType<typeof montar>>;

const teclas = () =>
  TestBed.inject(AtajosServicio)
    .visibles()
    .map((a) => a.tecla);
const facturadores = () => capa().querySelectorAll('app-facturar-dialogo').length;
async function altU(m: M): Promise<void> {
  pulsar('u', document.activeElement ?? document, { altKey: true });
  await asentar(m.f);
}

describe('IT-166: `Alt+U` factura donde está el botón (FR-POS-009, DEC-201)', () => {
  afterEach(() => {
    limpiar();
    facturable.set(true);
  });

  it('abre lo mismo que el botón, una sola vez, y la tecla se ve en él', async () => {
    const m = await montar();
    expect(teclas()).not.toContain('Alt U');
    await m.estado();
    expect(capa().querySelector('[data-facturar-venta] kbd')?.textContent).toBe('Alt+U');
    expect(teclas()).toContain('Alt U');
    expect(await violacionesAxe(capa())).toEqual([]);
    await altU(m);
    expect(facturadores()).toBe(1);
    await altU(m);
    await altU(m);
    expect(facturadores()).toBe(1);
    expect(m.ctl.match(`${F}/preparacion`)).toHaveLength(1);
    expect(m.ctl.match((r) => r.method !== 'GET')).toHaveLength(0);
  });

  it('sin botón visible no hace nada: sin estado todavía', async () => {
    const m = await montar();
    await altU(m);
    expect(facturadores()).toBe(0);
    m.ctl.expectNone(`${F}/preparacion`);
  });

  it('BR-FIS-002: en una venta ya amparada no hay tecla ni factura', async () => {
    const m = await montar();
    await m.estado({ documentoId: 'd-1', amparado: true, comprobanteId: 'f-1', tipo: 'ingreso' });
    expect(teclas()).not.toContain('Alt U');
    await altU(m);
    expect(facturadores()).toBe(0);
    m.ctl.expectNone(`${F}/preparacion`);
  });

  it('al dejar de ser facturable la tecla se da de baja', async () => {
    const m = await montar();
    await m.estado();
    facturable.set(false);
    await asentar(m.f);
    expect(teclas()).not.toContain('Alt U');
    await altU(m);
    expect(facturadores()).toBe(0);
  });

  it('sin permiso de emitir no hay tecla', async () => {
    const m = await montar(['fis.comprobante.consultar']);
    await m.estado();
    await altU(m);
    expect(teclas()).not.toContain('Alt U');
    expect(facturadores()).toBe(0);
  });

  it('sin la bandera `fis` no existe', async () => {
    const m = await montar(TODOS, false);
    await altU(m);
    expect(teclas()).not.toContain('Alt U');
    expect(facturadores()).toBe(0);
    m.ctl.expectNone(`${F}/documentos/d-1`);
  });

  it('con otro diálogo encima no factura', async () => {
    const m = await montar();
    await m.estado();
    m.superposicion.abrirDialogo(OtroDialogo, { titulo: 'Otro' });
    await asentar(m.f);
    await altU(m);
    expect(facturadores()).toBe(0);
    m.ctl.expectNone(`${F}/preparacion`);
  });

  it('al cerrar el diálogo se da de baja', async () => {
    const m = await montar();
    await m.estado();
    m.superposicion.cerrarTodo();
    await asentar(m.f);
    expect(teclas()).not.toContain('Alt U');
  });
});
