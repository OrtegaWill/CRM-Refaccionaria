import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { boton, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { permitirSalida } from './captura-sesion';

const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement;
const esperar = (ms = 30) => new Promise<void>((r) => setTimeout(r, ms));

describe('Salir de una pantalla con una captura a medias (IT-030, revisión)', () => {
  afterEach(limpiar);

  async function montar(conCaptura: boolean) {
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.conteo.ejecutar'));
    if (conCaptura) TestBed.inject(CapturaServicio).registrar(() => true);
    return TestBed.inject(Injector);
  }

  it('sin captura deja salir sin preguntar', async () => {
    const inj = await montar(false);
    expect(await permitirSalida(inj)).toBe(true);
    expect(dialogo()).toBeNull();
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
