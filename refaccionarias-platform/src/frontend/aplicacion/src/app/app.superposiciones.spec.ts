import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { NotificacionServicio, SuperposicionServicio } from '@ui';
import { API, conSesion, configurar, limpiar } from '../pruebas/aplicacion';
import { confirmar } from './administracion/compartido/confirmacion';
import { App } from './app';
import { PaletaServicio } from './paleta/paleta.servicio';

@Component({ template: '<p data-secreto>Costo de referencia 80.50 y constancia fiscal</p>' })
class Secreto {}

/** App trae el servicio de superposiciones con una importación diferida: se espera a que lo tenga, no un tiempo (F-3). */
async function conSuperposiciones(f: ComponentFixture<App>) {
  await vi.dynamicImportSettled();
  await vi.waitFor(() =>
    expect(f.componentInstance['superposicion']).toBe(TestBed.inject(SuperposicionServicio)),
  );
}

/** Monta la aplicación con sesión y deja el cascarón (que se carga con @defer) ya pintado. */
async function montar() {
  const ctl = configurar();
  const f = TestBed.createComponent(App);
  f.detectChanges();
  ctl.expectOne(`${API}/core/salud`);
  await conSesion(ctl);
  f.detectChanges();
  await f.whenStable();
  f.detectChanges();
  await conSuperposiciones(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const sesion = () => TestBed.inject(SesionServicio);
const superposicion = () => TestBed.inject(SuperposicionServicio);
const abiertos = () =>
  document.querySelectorAll(
    '.cdk-overlay-container [role="dialog"], .cdk-overlay-container [role="alertdialog"]',
  ).length;
const tick = () => new Promise((r) => setTimeout(r));

describe('Nada abierto sobrevive a la salida de la sesión (IT-029; revisor, ciclo 1)', () => {
  afterEach(limpiar);

  it('el cierre por la persona cierra un panel, un diálogo de confirmación, la paleta y las notificaciones', async () => {
    const { f } = await montar();
    superposicion().abrirPanel(Secreto, { titulo: 'Con costos' });
    void confirmar(superposicion(), {
      titulo: 'Cambios sin guardar',
      mensaje: 'Se perderán',
      textoConfirmar: 'Salir',
    });
    TestBed.inject(PaletaServicio).abrir();
    TestBed.inject(NotificacionServicio).mostrar('Constancia de Ana guardada');
    await tick();
    expect(abiertos()).toBe(3);
    sesion().cerrarLocal('usuario');
    f.detectChanges();
    await f.whenStable();
    expect(abiertos()).toBe(0);
    expect(document.body.textContent).not.toContain('Costo de referencia');
    expect(TestBed.inject(NotificacionServicio).actual()).toBeNull();
  });

  it('una PC revocada o suspendida también cierra todo', async () => {
    const { f } = await montar();
    superposicion().abrirPanel(Secreto, { titulo: 'Con costos' });
    await tick();
    sesion().revocarTerminal();
    f.detectChanges();
    await f.whenStable();
    expect(abiertos()).toBe(0);
    expect(document.body.textContent).not.toContain('Costo de referencia');
  });

  it('un cambio de usuario cierra lo abierto', async () => {
    const { f } = await montar();
    superposicion().abrirPanel(Secreto, { titulo: 'Con costos' });
    await tick();
    (sesion() as unknown as { _usuario: { set(v: string): void } })._usuario.set('beto');
    f.detectChanges();
    await f.whenStable();
    expect(abiertos()).toBe(0);
  });

  it('lo que llega tarde no reabre nada: ni panel, ni diálogo, ni paleta', async () => {
    const { f } = await montar();
    sesion().cerrarLocal('usuario');
    f.detectChanges();
    await f.whenStable();
    const ref = superposicion().abrirPanel(Secreto, { titulo: 'Tarde' });
    let resultado: unknown = 'sin emitir';
    ref.cerrado.subscribe((r) => (resultado = r));
    TestBed.inject(PaletaServicio).abrir();
    expect(abiertos()).toBe(0);
    expect(resultado).toBeUndefined();
  });

  it('con la pantalla bloqueada (la misma persona) lo abierto no se cierra pero queda inaccesible, y no se abre nada nuevo', async () => {
    const { f, el } = await montar();
    superposicion().abrirPanel(Secreto, { titulo: 'Con costos' });
    await tick();
    sesion().bloquear();
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    expect(el.querySelector('app-pantalla-bloqueo')).not.toBeNull();
    const capa = document.querySelector('.cdk-overlay-container') as HTMLElement;
    expect(capa.hasAttribute('inert')).toBe(true);
    expect(abiertos()).toBe(1);
    superposicion().abrirPanel(Secreto, { titulo: 'Nuevo' });
    expect(abiertos()).toBe(1);
  });

  it('una sesión vencida también deja lo abierto inaccesible bajo la pantalla de contraseña', async () => {
    const { f, el } = await montar();
    superposicion().abrirPanel(Secreto, { titulo: 'Con costos' });
    await tick();
    sesion().vencer();
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    expect(el.querySelector('app-pantalla-bloqueo')).not.toBeNull();
    expect(document.querySelector('.cdk-overlay-container')?.hasAttribute('inert')).toBe(true);
  });

  it('al volver a entrar se puede abrir de nuevo', async () => {
    const { f, ctl } = await montar();
    sesion().cerrarLocal('usuario');
    f.detectChanges();
    await f.whenStable();
    await conSesion(ctl);
    f.detectChanges();
    await f.whenStable();
    superposicion().abrirPanel(Secreto, { titulo: 'Otra vez' });
    await tick();
    expect(abiertos()).toBe(1);
  });
});
