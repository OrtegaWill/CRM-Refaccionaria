import { TestBed } from '@angular/core/testing';
import { DispositivoServicio, MENSAJE_ACTIVACION_NO_VALIDA } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  campoPorEtiqueta,
  configurarConPc,
  escribir,
  esperarPeticion,
  limpiar,
} from '../../pruebas/aplicacion';
import { ActivarPc } from './activar-pc';

/**
 * Teclado completo en «Activar esta computadora» (IT-966; SPEC-SYN-001 §6; diseno-interfaz.md §7). Equivalencia: Tab =
 * orden del DOM; Enter = evento `submit`. Sin esperas fijas (la firma asíncrona se espera por la petición). Datos ficticios.
 */
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';
const ACTIVACION = `${API}/syn/activacion`;

async function montar() {
  vi.stubGlobal('isSecureContext', true);
  vi.stubGlobal('indexedDB', {});
  const { ctl } = await configurarConPc(null);
  const f = TestBed.createComponent(ActivarPc);
  document.body.appendChild(f.nativeElement);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const codigo = () => campoPorEtiqueta(el, 'Código de activación')!;
  const form = () => el.querySelector('form')!;
  return { f, el, ctl, codigo, form };
}
const submit = () => new Event('submit', { cancelable: true });

describe('Activar esta computadora con teclado (IT-966; seguridad y acceso)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
    document.querySelectorAll('app-activar-pc').forEach((e) => e.remove());
  });

  it('CP-SYN-TECLADO-1: controles nativos, orden código, nombre, Activar; sin tabindex positivo; etiquetas enlazadas; axe limpio', async () => {
    const { el } = await montar();
    const orden = Array.from(el.querySelectorAll<HTMLElement>(FOCALIZABLES));
    expect(orden.map((c) => c.tagName)).toEqual(['INPUT', 'INPUT', 'BUTTON']);
    expect(orden.map((c) => (c as HTMLInputElement).type)).toEqual(['text', 'text', 'submit']);
    expect(orden[2].textContent).toContain('Activar esta computadora');
    expect(el.querySelectorAll('[tabindex]:not([tabindex="0"]):not([tabindex="-1"])')).toHaveLength(
      0,
    );
    for (const c of orden.slice(0, 2))
      expect(el.querySelector(`label[for="${c.id}"]`)?.textContent).toBeTruthy();
    expect(el.querySelector('input[type="password"]')).toBeNull();
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('CP-SYN-TECLADO-1 (IT-973): activar PC no declara autocomplete (sin cambio)', async () => {
    const { codigo } = await montar();
    expect(codigo().hasAttribute('autocomplete')).toBe(false);
  });

  it('CP-SYN-TECLADO-2: Enter doble sale como una sola activación', async () => {
    const { f, el, ctl, codigo, form } = await montar();
    escribir(codigo(), '12345678');
    await asentar(f);
    const activar = vi.spyOn(TestBed.inject(DispositivoServicio), 'activar');
    form().dispatchEvent(submit());
    form().dispatchEvent(submit());
    expect(activar).toHaveBeenCalledTimes(1);
    const primera = await esperarPeticion(ctl, ACTIVACION);
    await asentar(f);
    ctl.expectNone(ACTIVACION);
    expect((primera.request.body as { codigo: string }).codigo).toBe('12345678');
    primera.flush(
      {
        dispositivoId: 'pc-9',
        sucursal: { id: 's', codigo: 'MAT', nombre: 'Matriz' },
        tipo: 'caja',
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(f);
    expect(el.isConnected).toBe(true);
  });

  it('CP-SYN-TECLADO-3: con 422 el mensaje es role=alert, uniforme, y el foco queda dentro de la pantalla', async () => {
    const { f, el, ctl, codigo, form } = await montar();
    escribir(codigo(), '00000000');
    codigo().focus();
    form().dispatchEvent(submit());
    (await esperarPeticion(ctl, ACTIVACION)).flush(
      { codigo: 'syn.activacion.no_valida' },
      { status: 422, statusText: 'x' },
    );
    await asentar(f);
    const aviso = el.querySelector('[data-error]')!;
    expect(aviso.getAttribute('role')).toBe('alert');
    expect(aviso.textContent).toContain(MENSAJE_ACTIVACION_NO_VALIDA);
    expect(document.activeElement).not.toBe(document.body);
    expect(el.contains(document.activeElement)).toBe(true);
    expect(codigo().value).toBe('');
  });

  it('CP-SYN-TECLADO-4: un código inválido queda aria-invalid, enlazado a su mensaje, sin petición', async () => {
    const { f, el, ctl, codigo, form } = await montar();
    escribir(codigo(), '123');
    form().dispatchEvent(submit());
    await asentar(f);
    expect(codigo().getAttribute('aria-invalid')).toBe('true');
    const mensaje = el.querySelector(`#${codigo().getAttribute('aria-describedby')}`);
    expect(mensaje?.getAttribute('role')).toBe('alert');
    expect(mensaje?.textContent).toContain('código de 8 dígitos');
    ctl.expectNone(ACTIVACION);
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
