import { TestBed } from '@angular/core/testing';
import { MENSAJE_CREDENCIALES } from '@nucleo';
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
} from '../../pruebas/aplicacion';
import { InicioSesion } from './inicio-sesion';

/**
 * Teclado completo en el inicio de sesión (IT-966; SPEC-CORE-001; diseno-interfaz.md §7 y §9). Equivalencia: jsdom no
 * simula Tab ni Enter sobre un botón; el orden de Tab se verifica como orden del DOM y Enter es el evento `submit` del
 * formulario. Sin esperas fijas. Datos ficticios.
 */
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';
const SECRETO = 'clave-ficticia-9X';
const SESIONES = `${API}/core/sesiones`;

async function montar() {
  const ctl = configurar();
  const f = TestBed.createComponent(InicioSesion);
  document.body.appendChild(f.nativeElement);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const enviar = async () => {
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await asentar(f);
  };
  return { f, el, ctl, enviar };
}
const llenar = (el: HTMLElement) => {
  escribir(campoPorEtiqueta(el, 'Usuario'), 'ana');
  escribir(campoPorEtiqueta(el, 'Contraseña'), SECRETO);
};

describe('Inicio de sesión con teclado (IT-966; seguridad y acceso)', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-inicio-sesion').forEach((e) => e.remove());
  });

  it('CP-CORE-TECLADO-1: controles nativos, orden usuario, contraseña, Entrar y sin tabindex positivo', async () => {
    const { el } = await montar();
    const orden = Array.from(el.querySelectorAll<HTMLElement>(FOCALIZABLES));
    expect(orden.map((c) => c.tagName)).toEqual(['INPUT', 'INPUT', 'BUTTON']);
    expect(orden.map((c) => (c as HTMLInputElement).type)).toEqual(['text', 'password', 'submit']);
    expect(el.querySelectorAll('[tabindex]:not([tabindex="0"]):not([tabindex="-1"])')).toHaveLength(
      0,
    );
    // Cada campo tiene etiqueta enlazada: su nombre accesible es la etiqueta.
    for (const e of ['Usuario', 'Contraseña']) {
      const i = campoPorEtiqueta(el, e)!;
      expect(el.querySelector(`label[for="${i.id}"]`)?.textContent).toBe(e);
    }
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('BR-CORE-003: la contraseña es type=password y no aparece en ningún atributo, ni antes ni después del error', async () => {
    const { f, el, ctl, enviar } = await montar();
    llenar(el);
    await asentar(f);
    expect(campoPorEtiqueta(el, 'Contraseña')!.type).toBe('password');
    expect(el.outerHTML).not.toContain(SECRETO);
    await enviar();
    ctl.expectOne(SESIONES).flush({}, { status: 401, statusText: 'x' });
    await asentar(f);
    expect(el.outerHTML).not.toContain(SECRETO);
    expect(campoPorEtiqueta(el, 'Contraseña')!.value).toBe('');
  });

  it('CP-CORE-TECLADO-2: Enter doble con los datos escritos sale como una sola petición', async () => {
    const { f, el, ctl } = await montar();
    llenar(el);
    await asentar(f);
    const form = el.querySelector('form')!;
    form.dispatchEvent(new Event('submit', { cancelable: true }));
    form.dispatchEvent(new Event('submit', { cancelable: true }));
    await asentar(f);
    ctl.expectOne(SESIONES).flush(respuestaDeInicio());
  });

  it('CP-CORE-TECLADO-3: con 401 el mensaje es role=alert y el foco queda dentro del formulario', async () => {
    const { f, el, ctl, enviar } = await montar();
    llenar(el);
    campoPorEtiqueta(el, 'Usuario')!.focus();
    await enviar();
    ctl
      .expectOne(SESIONES)
      .flush(
        { codigo: 'core.sesion.credenciales_o_acceso_no_validos' },
        { status: 401, statusText: 'x' },
      );
    await asentar(f);
    expect(el.textContent).toContain(MENSAJE_CREDENCIALES);
    expect(el.querySelector('[role="alert"], ui-aviso[role="alert"]')).not.toBeNull();
    // IT-973: el foco pasa a la contraseña vacía, no se queda donde estaba.
    expect(document.activeElement).toBe(campoPorEtiqueta(el, 'Contraseña'));
  });

  it('BR-CORE-003 (IT-973): usuario y contraseña declaran autocomplete=username y current-password', async () => {
    const { el } = await montar();
    expect(campoPorEtiqueta(el, 'Usuario')!.getAttribute('autocomplete')).toBe('username');
    expect(campoPorEtiqueta(el, 'Contraseña')!.getAttribute('autocomplete')).toBe(
      'current-password',
    );
  });

  it('CP-CORE-TECLADO-4 (IT-973): con campos vacíos el foco va al primer campo con error', async () => {
    const { el, enviar } = await montar();
    campoPorEtiqueta(el, 'Contraseña')!.focus();
    await enviar();
    expect(document.activeElement).toBe(campoPorEtiqueta(el, 'Usuario'));
  });

  it('CP-CORE-TECLADO-4: el campo vacío queda marcado con aria-invalid y enlazado a su mensaje (aria-describedby)', async () => {
    const { el, enviar } = await montar();
    await enviar();
    for (const [etiqueta, texto] of [
      ['Usuario', 'Escribe tu usuario.'],
      ['Contraseña', 'Escribe tu contraseña.'],
    ]) {
      const i = campoPorEtiqueta(el, etiqueta)!;
      expect(i.getAttribute('aria-invalid')).toBe('true');
      const mensaje = el.querySelector(`#${i.getAttribute('aria-describedby')}`);
      expect(mensaje?.textContent).toBe(texto);
      expect(mensaje?.getAttribute('role')).toBe('alert');
    }
    expect(boton(el, 'Entrar')).not.toBeNull();
  });
});
