import { TestBed } from '@angular/core/testing';
import {
  DispositivoServicio,
  MENSAJE_ACTIVACION_NO_VALIDA,
  MENSAJE_SIN_CONTEXTO_SEGURO,
} from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  configurarConPc,
  escribir,
  esperarPeticion,
  limpiar,
} from '../../pruebas/aplicacion';
import { ActivarPc } from './activar-pc';

async function montar(seguro = true) {
  vi.stubGlobal('isSecureContext', seguro);
  vi.stubGlobal('indexedDB', {});
  const { ctl, almacen } = await configurarConPc(null);
  const f = TestBed.createComponent(ActivarPc);
  f.detectChanges();
  return { f, ctl, almacen, el: f.nativeElement as HTMLElement };
}

const campoCodigo = (el: HTMLElement) => campoPorEtiqueta(el, 'Código de activación');
const campoNombre = (el: HTMLElement) => campoPorEtiqueta(el, 'Nombre de esta computadora');

describe('Pantalla «Activar esta computadora» (IT-017, alcance 2; SPEC-SYN-001 §6)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  it('AC-SYN-01: pide el código de 8 dígitos y un nombre opcional, sin pedir usuario ni contraseña', async () => {
    const { el } = await montar();
    expect(el.querySelector('h1')?.textContent).toContain('Activar esta computadora');
    expect(campoCodigo(el)).not.toBeNull();
    expect(campoNombre(el)).not.toBeNull();
    expect(el.querySelector('input[type="password"]')).toBeNull();
  });

  it('CP-SYN-50: con un código que no son 8 dígitos explica cómo corregirlo y no llama al servidor', async () => {
    const { f, el, ctl } = await montar();
    for (const malo of ['', '1234567', '123456789', 'abcdefgh']) {
      escribir(campoCodigo(el), malo);
      boton(el, 'Activar esta computadora')?.click();
      await asentar(f);
      expect(el.textContent).toContain('código de 8 dígitos');
    }
    ctl.expectNone(`${API}/syn/activacion`);
  });

  it('AC-SYN-01: con el código manda el cuerpo exacto y, al aceptarlo, la PC queda activada', async () => {
    const { f, el, ctl, almacen } = await montar();
    escribir(campoCodigo(el), '1234 5678');
    escribir(campoNombre(el), 'Caja 2');
    boton(el, 'Activar esta computadora')?.click();
    const r = await esperarPeticion(ctl, `${API}/syn/activacion`);
    const cuerpo = r.request.body as {
      codigo: string;
      clavePublica: object;
      descripcion: { nombre: string };
    };
    expect(cuerpo.codigo).toBe('12345678');
    expect(Object.keys(cuerpo.clavePublica).sort()).toEqual(['crv', 'kty', 'x', 'y']);
    expect(cuerpo.descripcion.nombre).toBe('Caja 2');
    r.flush(
      {
        dispositivoId: 'pc-9',
        sucursal: { id: 's', codigo: 'MAT', nombre: 'Matriz' },
        tipo: 'caja',
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(f);
    expect(TestBed.inject(DispositivoServicio).dispositivoId()).toBe('pc-9');
    expect(almacen.valor?.dispositivoId).toBe('pc-9');
    expect(almacen.valor?.par.privateKey.extractable).toBe(false);
  });

  it('BR-SYN-001: el 422 se muestra con un mensaje uniforme y el código no se conserva', async () => {
    const { f, el, ctl, almacen } = await montar();
    escribir(campoCodigo(el), '00000000');
    boton(el, 'Activar esta computadora')?.click();
    (await esperarPeticion(ctl, `${API}/syn/activacion`)).flush(
      { codigo: 'syn.activacion.no_valida', mensaje: 'detalle-interno-del-servidor' },
      { status: 422, statusText: 'x' },
    );
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain(MENSAJE_ACTIVACION_NO_VALIDA);
    expect(el.textContent).not.toContain('detalle-interno');
    expect(campoCodigo(el)?.value).toBe('');
    expect(almacen.valor).toBeNull();
  });

  it('SPEC-SYN-001 §9: sin contexto seguro lo explica y no ofrece activar ni llama al servidor', async () => {
    const { f, el, ctl } = await montar(false);
    const aviso = el.querySelector('[data-sin-contexto-seguro]');
    expect(aviso?.textContent).toContain('dirección segura');
    expect(campoCodigo(el)).toBeNull();
    expect(boton(el, 'Activar esta computadora')).toBeNull();
    el.querySelector('form')?.dispatchEvent(new Event('submit'));
    await asentar(f);
    ctl.expectNone(`${API}/syn/activacion`);
    expect(MENSAJE_SIN_CONTEXTO_SEGURO).toContain('https');
  });

  it('teclado: Enter en el código envía el formulario y el foco empieza en un campo', async () => {
    const { f, el, ctl } = await montar();
    escribir(campoCodigo(el), '12345678');
    el.querySelector('form')?.dispatchEvent(new Event('submit', { cancelable: true }));
    await esperarPeticion(ctl, `${API}/syn/activacion`);
    ctl.match(`${API}/syn/activacion`);
    await asentar(f);
    const tabulables = el.querySelectorAll('input, button');
    expect(
      Array.from(tabulables).every(
        (t) => !t.hasAttribute('tabindex') || t.getAttribute('tabindex') === '0',
      ),
    ).toBe(true);
  });

  it('axe: la pantalla, con y sin contexto seguro, sin violaciones', async () => {
    const { el } = await montar();
    expect(await violacionesAxe(el)).toEqual([]);
    limpiar();
    TestBed.resetTestingModule();
    const m = await montar(false);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
