import { TestBed } from '@angular/core/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  configurar,
  escribir,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
} from '../../pruebas/aplicacion';
import { CambioContrasena } from './cambio-contrasena';

const CAMBIO = `${API}/core/sesiones/contrasena`;
const ETIQUETAS = ['Contraseña actual', 'Contraseña nueva', 'Repite la contraseña nueva'];

async function montar() {
  const ctl = configurar();
  const sesion = TestBed.inject(SesionServicio);
  const p = sesion.iniciar('ana', 'secreta-123');
  ctl
    .expectOne(`${API}/core/sesiones`)
    .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
  await p;
  responderPermisos(ctl, []);
  const f = TestBed.createComponent(CambioContrasena);
  document.body.appendChild(f.nativeElement);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const campos = () => ETIQUETAS.map((e) => campoPorEtiqueta(el, e)!);
  const enviar = async (actual: string, nueva: string, repetida = nueva) => {
    [actual, nueva, repetida].forEach((v, i) => escribir(campos()[i], v));
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await asentar(f);
  };
  return { f, el, ctl, sesion, campos, enviar };
}

describe('Cambio de contraseña obligatorio (IT-150; SPEC-CORE-001, FR-CORE-005)', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-cambio-contrasena').forEach((e) => e.remove());
  });

  it('es un diálogo modal con tres campos de contraseña y el foco en la actual', async () => {
    const { el, campos } = await montar();
    expect(el.querySelector('[role="dialog"]')?.getAttribute('aria-modal')).toBe('true');
    expect(campos().map((c) => c.type)).toEqual(['password', 'password', 'password']);
    expect(document.activeElement).toBe(campos()[0]);
    expect(el.textContent).toContain('De 4 a 8 caracteres');
  });

  it('teclado: el botón principal envía el formulario (Enter) y el de cerrar sesión no', async () => {
    const { el } = await montar();
    expect(boton(el, 'Cambiar contraseña')?.type).toBe('submit');
    expect(boton(el, 'Cerrar sesión')?.type).toBe('button');
  });

  it('cada error de validación va en su campo y no sale ninguna petición', async () => {
    const { campos, enviar, ctl } = await montar();
    await enviar('', 'abc', 'abd');
    expect(campos().map((c) => c.getAttribute('aria-invalid'))).toEqual(['true', 'true', 'true']);
    ctl.expectNone(CAMBIO);
  });

  it('manda el cuerpo exacto, bloquea el doble envío y con 204 libera la sesión y limpia', async () => {
    const { f, el, campos, enviar, ctl, sesion } = await montar();
    await enviar('provisional', 'nueva12');
    expect(boton(el, 'Cambiar contraseña')?.disabled).toBe(true);
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    const p = ctl.expectOne(CAMBIO);
    expect(p.request.method).toBe('POST');
    expect(p.request.body).toEqual({ contrasenaActual: 'provisional', contrasenaNueva: 'nueva12' });
    p.flush(null, { status: 204, statusText: 'x' });
    await asentar(f);
    expect(sesion.debeCambiarContrasena()).toBe(false);
    expect(campos().map((c) => c.value)).toEqual(['', '', '']);
    expect(el.querySelector('ui-aviso')).toBeNull();
  });

  it.each([
    [
      422,
      { codigo: 'core.usuario.contrasena_actual_incorrecta' },
      'La contraseña actual no es correcta.',
    ],
    [422, { codigo: 'core.usuario.bloqueo_temporal' }, 'bloqueada de forma temporal'],
    [
      422,
      { codigo: 'core.usuario.contrasena_no_cumple_politica', detalle: [{ mensaje: 'comun' }] },
      'La contraseña es demasiado común.',
    ],
    [500, {}, 'problema del servidor'],
  ])(
    'error %i %j: aviso con su mensaje, campos vacíos y se puede reintentar',
    async (status, cuerpo, texto) => {
      const { f, el, campos, enviar, ctl, sesion } = await montar();
      await enviar('provisional', 'nueva12');
      ctl.expectOne(CAMBIO).flush(cuerpo, { status, statusText: 'x' });
      await asentar(f);
      expect(el.querySelector('[role="alert"]')?.textContent).toContain(texto);
      expect(campos().map((c) => c.value)).toEqual(['', '', '']);
      expect(sesion.debeCambiarContrasena()).toBe(true);
      expect(boton(el, 'Cambiar contraseña')?.disabled).toBe(false);
      expect(await violacionesAxe(el)).toEqual([]);
    },
  );

  it('«Cerrar sesión» sin captura cierra; con captura pide confirmación', async () => {
    const { el, sesion, ctl } = await montar();
    const quitar = TestBed.inject(CapturaServicio).registrar(() => true);
    boton(el, 'Cerrar sesión')?.click();
    expect(sesion.cierrePendiente()).toBe(true);
    ctl.expectNone(`${API}/core/sesiones`);
    sesion.cancelarCierre();
    quitar();
    boton(el, 'Cerrar sesión')?.click();
    expect(sesion.estado()).toBe('sin-sesion');
    ctl.expectOne(`${API}/core/sesiones`);
  });

  it('axe: sin errores y con errores de campo', async () => {
    const { el, enviar } = await montar();
    expect(await violacionesAxe(el)).toEqual([]);
    await enviar('', '');
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
