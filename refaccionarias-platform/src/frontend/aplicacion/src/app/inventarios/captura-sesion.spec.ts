import { Component, Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { EntradaDeTicket } from '@nucleo/ventas';
import { boton, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { capturaDeLaSesion, permitirSalida } from './captura-sesion';

const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement;
const esperar = (ms = 30) => new Promise<void>((r) => setTimeout(r, ms));

@Component({ template: '' })
class PantallaConCaptura {
  constructor() {
    capturaDeLaSesion(
      () => true,
      () => undefined,
    );
  }
}

describe('Salir de una pantalla con una captura a medias (IT-030, revisión)', () => {
  afterEach(limpiar);

  async function montar(conCaptura: boolean) {
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.conteo.ejecutar'));
    if (conCaptura) TestBed.inject(CapturaServicio).registrarDePantalla(() => true);
    return TestBed.inject(Injector);
  }

  it('sin captura deja salir sin preguntar', async () => {
    const inj = await montar(false);
    expect(await permitirSalida(inj)).toBe(true);
    expect(dialogo()).toBeNull();
  });

  it('IT-230: un registro que no vive en la pantalla (importación, lo juntado) no pregunta al salir y sí al cerrar sesión', async () => {
    const inj = await montar(false);
    const captura = TestBed.inject(CapturaServicio);
    captura.registrar(() => true);
    const salir = permitirSalida(inj);
    await esperar();
    expect(dialogo()).toBeNull();
    expect(await salir).toBe(true);
    expect(captura.hay()).toBe(true);
  });

  it('IT-230: al quitar la captura de la pantalla deja de preguntar, y queda lo ajeno para el cierre', async () => {
    const inj = await montar(false);
    const captura = TestBed.inject(CapturaServicio);
    const quitar = captura.registrarDePantalla(() => true);
    expect(captura.hayEnPantalla()).toBe(true);
    expect(captura.hay()).toBe(true);
    quitar();
    expect(captura.hayEnPantalla()).toBe(false);
    expect(captura.hay()).toBe(false);
    expect(await permitirSalida(inj)).toBe(true);
  });

  it('IT-230: la captura de una pantalla pregunta mientras vive, y al destruirse ya no', async () => {
    const inj = await montar(false);
    const f = TestBed.createComponent(PantallaConCaptura);
    const salir = permitirSalida(inj);
    await esperar();
    boton(dialogo(), 'Cancelar')?.click();
    expect(await salir).toBe(false);
    f.destroy();
    expect(await permitirSalida(inj)).toBe(true);
  });

  it('IT-230: lo juntado para cotizar se conserva al salir: no se ofrece «Salir y descartar»', async () => {
    const inj = await montar(false);
    const entrada = TestBed.inject(EntradaDeTicket);
    entrada.agregar({ conceptoId: 'k-0', codigo: 'COD-0', nombre: 'Pieza de prueba' }, null);
    const salir = permitirSalida(inj);
    await esperar();
    expect(dialogo()).toBeNull();
    expect(await salir).toBe(true);
    expect(entrada.hay()).toBe(true);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(true);
  });

  it('con captura pregunta: «Cancelar» se queda y «Salir y descartar» sale', async () => {
    const inj = await montar(true);
    const quedarse = permitirSalida(inj);
    await esperar();
    expect(dialogo().textContent).toContain('Hay una captura sin guardar');
    boton(dialogo(), 'Cancelar')?.click();
    expect(await quedarse).toBe(false);
    const salir = permitirSalida(inj);
    await esperar();
    boton(dialogo(), 'Salir y descartar')?.click();
    expect(await salir).toBe(true);
  });

  it('con la sesión terminada no pregunta: la salida por cierre de sesión no se bloquea', async () => {
    const inj = await montar(true);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    expect(await permitirSalida(inj)).toBe(true);
    expect(dialogo()).toBeNull();
  });
});
