import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  campoPorEtiqueta,
  configurar,
  escribir,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
} from '../../pruebas/aplicacion';
import { CambioContrasena } from './cambio-contrasena';

/**
 * Teclado completo en el cambio de contraseña obligatorio (IT-966; SPEC-CORE-001, FR-CORE-005; diseno-interfaz.md §7).
 * Equivalencia: Tab = orden del DOM; Enter = evento `submit`. Sin esperas fijas. Datos ficticios.
 */
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';
const CAMBIO = `${API}/core/sesiones/contrasena`;
const ETIQUETAS = ['Contraseña actual', 'Contraseña nueva', 'Repite la contraseña nueva'];
const ACTUAL = 'prov7Q';
const NUEVA = 'nu3va9';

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
  const llenar = (a = ACTUAL, n = NUEVA, r = n) =>
    [a, n, r].forEach((v, i) => escribir(campos()[i], v));
  const form = () => el.querySelector('form')!;
  return { f, el, ctl, campos, llenar, form };
}
const submit = () => new Event('submit', { cancelable: true });

describe('Cambio de contraseña con teclado (IT-966; seguridad y acceso)', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-cambio-contrasena').forEach((e) => e.remove());
  });

  it('CP-CORE-TECLADO-5: controles nativos, orden actual, nueva, repetida, Cambiar, Cerrar sesión; sin tabindex positivo; axe limpio', async () => {
    const { el, campos } = await montar();
    const orden = Array.from(el.querySelectorAll<HTMLElement>(FOCALIZABLES));
    expect(orden.map((c) => c.tagName)).toEqual(['INPUT', 'INPUT', 'INPUT', 'BUTTON', 'BUTTON']);
    expect(orden.slice(0, 3)).toEqual(campos());
    expect(orden.map((c) => (c as HTMLInputElement).type)).toEqual([
      'password',
      'password',
      'password',
      'submit',
      'button',
    ]);
    expect(orden[3].textContent).toContain('Cambiar contraseña');
    expect(orden[4].textContent).toContain('Cerrar sesión');
    expect(el.querySelectorAll('[tabindex]:not([tabindex="0"]):not([tabindex="-1"])')).toHaveLength(
      0,
    );
    for (const c of campos())
      expect(el.querySelector(`label[for="${c.id}"]`)?.textContent).toBeTruthy();
    expect(document.activeElement).toBe(campos()[0]);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('CP-CORE-TECLADO-6: Esc no cierra el diálogo obligatorio (solo «Cerrar sesión» sale)', async () => {
    const { f, el, ctl } = await montar();
    el.querySelector('[role="dialog"]')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await asentar(f);
    expect(el.querySelector('[role="dialog"]')).not.toBeNull();
    ctl.expectNone(CAMBIO);
  });

  it('BR-CORE-003: las tres contraseñas no aparecen en ningún atributo, ni antes ni después del error', async () => {
    const { f, el, ctl, llenar, form } = await montar();
    llenar();
    await asentar(f);
    expect(el.outerHTML).not.toContain(ACTUAL);
    expect(el.outerHTML).not.toContain(NUEVA);
    form().dispatchEvent(submit());
    await asentar(f);
    ctl
      .expectOne(CAMBIO)
      .flush(
        { codigo: 'core.usuario.contrasena_actual_incorrecta' },
        { status: 422, statusText: 'x' },
      );
    await asentar(f);
    expect(el.outerHTML).not.toContain(ACTUAL);
    expect(el.outerHTML).not.toContain(NUEVA);
  });

  it('CP-CORE-TECLADO-7: Enter doble sale como una sola petición, con el cuerpo exacto', async () => {
    const { f, ctl, llenar, form } = await montar();
    llenar();
    await asentar(f);
    form().dispatchEvent(submit());
    form().dispatchEvent(submit());
    await asentar(f);
    const p = ctl.expectOne(CAMBIO);
    expect(p.request.body).toEqual({ contrasenaActual: ACTUAL, contrasenaNueva: NUEVA });
    p.flush(null, { status: 204, statusText: 'x' });
  });

  it('CP-CORE-TECLADO-8: con 422 el mensaje es role=alert y el foco queda dentro del diálogo', async () => {
    const { f, el, ctl, campos, llenar, form } = await montar();
    llenar();
    campos()[2].focus();
    form().dispatchEvent(submit());
    await asentar(f);
    ctl
      .expectOne(CAMBIO)
      .flush(
        { codigo: 'core.usuario.contrasena_actual_incorrecta' },
        { status: 422, statusText: 'x' },
      );
    await asentar(f);
    expect(el.querySelector('ui-aviso[role="alert"]')?.textContent).toContain(
      'La contraseña actual no es correcta.',
    );
    // IT-973: el foco pasa al primer campo (contraseña actual), ya vacío.
    expect(document.activeElement).toBe(campos()[0]);
  });

  it('BR-CORE-003 (IT-973): actual es current-password y las dos nuevas son new-password', async () => {
    const { campos } = await montar();
    expect(campos().map((c) => c.getAttribute('autocomplete'))).toEqual([
      'current-password',
      'new-password',
      'new-password',
    ]);
  });

  it('CP-CORE-TECLADO-9 (IT-973): con errores locales el foco va al primer campo con error', async () => {
    const { f, campos, llenar, form } = await montar();
    llenar(ACTUAL, 'abc', 'abd');
    campos()[2].focus();
    form().dispatchEvent(submit());
    await asentar(f);
    expect(document.activeElement).toBe(campos()[1]);
  });

  it('CP-CORE-TECLADO-9: cada campo con error queda aria-invalid y enlazado a su mensaje', async () => {
    const { f, el, campos, llenar, form } = await montar();
    llenar('', 'abc', 'abd');
    form().dispatchEvent(submit());
    await asentar(f);
    for (const c of campos()) {
      expect(c.getAttribute('aria-invalid')).toBe('true');
      const mensaje = el.querySelector(`#${c.getAttribute('aria-describedby')}`);
      expect(mensaje?.textContent?.length).toBeGreaterThan(0);
      expect(mensaje?.getAttribute('role')).toBe('alert');
    }
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
