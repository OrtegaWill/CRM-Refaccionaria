import { TestBed } from '@angular/core/testing';
import { CanMatchFn } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  configurar,
  escribir,
  esperarPeticion,
  limpiar,
} from '../../pruebas/aplicacion';
import { routes } from '../app.routes';
import { AutorizarEquipo } from './autorizar-equipo';
import { detectarEquipo } from './detectar-equipo';

/** Pantalla «Autorizar equipo» de teléfonos y tabletas (IT-855; SPEC-SYN-001 §6.5; contrato de IT-854). Datos ficticios. */
const RUTA = `${API}/syn/activacion/movil`;
const CONTRASENA = 'Kf7mPq2WxZ9rTn4H';
const DESCARGA = `${API}/syn/activacion/movil/${'9F2C'.repeat(16)}`;
const RESPUESTA = { dispositivoId: 'eq-9', contrasena: CONTRASENA, descarga: DESCARGA };

const UA_ANDROID =
  'Mozilla/5.0 (Linux; Android 14; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Mobile Safari/537.36';
const UA_ANDROID_SAMSUNG =
  'Mozilla/5.0 (Linux; Android 14; K) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/26.0 Chrome/122.0 Mobile Safari/537.36';
const UA_ANDROID_FIREFOX = 'Mozilla/5.0 (Android 14; Mobile; rv:130.0) Gecko/130.0 Firefox/130.0';
const UA_IPHONE =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1';
const UA_IPHONE_CHROME =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/130.0 Mobile/15E148 Safari/604.1';
const UA_IPHONE_DENTRO_DE_APP =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148';
const UA_MAC =
  'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15';
const UA_WINDOWS =
  'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36';

async function montar(userAgent = UA_ANDROID) {
  if (Object.getPrototypeOf(navigator) !== Object.prototype)
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue(userAgent);
  const ctl = configurar();
  const f = TestBed.createComponent(AutorizarEquipo);
  document.body.appendChild(f.nativeElement);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const enviar = () =>
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
  const escribirCodigo = (c: string) => escribir(campoPorEtiqueta(el, 'Código de activación')!, c);
  return { f, el, ctl, enviar, escribirCodigo };
}

async function autorizar(userAgent = UA_ANDROID) {
  const m = await montar(userAgent);
  m.escribirCodigo('1234 5678');
  m.enviar();
  const peticion = await esperarPeticion(m.ctl, RUTA);
  peticion.flush(RESPUESTA, { status: 201, statusText: 'Created' });
  await asentar(m.f);
  return { ...m, peticion };
}

/** Todo lo que sobrevive a la pantalla en el navegador. */
const persistido = () =>
  JSON.stringify([
    Object.entries(localStorage),
    Object.entries(sessionStorage),
    document.cookie,
    history.state,
    location.href,
  ]);

describe('Autorizar equipo (IT-855)', () => {
  let guardar: ReturnType<typeof vi.spyOn>;
  let abrirBase: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    guardar = vi.spyOn(Storage.prototype, 'setItem');
    abrirBase = vi.fn();
    vi.stubGlobal('indexedDB', { open: abrirBase });
  });

  afterEach(() => {
    limpiar();
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    document.querySelectorAll('app-autorizar-equipo').forEach((e) => e.remove());
  });

  it.each([
    [UA_ANDROID, 'android'],
    [UA_IPHONE, 'ios'],
  ])('pide el certificado con el código y la plataforma exactos (%#)', async (ua, plataforma) => {
    const { peticion, el, ctl } = await autorizar(ua);
    expect(peticion.request.method).toBe('POST');
    expect(peticion.request.body).toEqual({ codigo: '12345678', plataforma });
    expect(el.querySelector('[data-contrasena]')?.textContent?.trim()).toBe(CONTRASENA);
    const enlace = el.querySelector('a.descarga')!;
    expect(enlace.getAttribute('href')).toBe(DESCARGA);
    // La única descarga la gasta la persona al tocar el enlace: la pantalla no la pide antes.
    ctl.expectNone(DESCARGA);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('el enlace sirve una sola vez y la contraseña sigue a la vista para instalar', async () => {
    const { el, f } = await autorizar();
    const enlace = el.querySelector<HTMLAnchorElement>('a.descarga')!;
    enlace.addEventListener('click', (e) => e.preventDefault());
    enlace.click();
    await asentar(f);
    expect(el.querySelector('a.descarga')).toBeNull();
    expect(el.querySelector('[data-descargado]')).not.toBeNull();
    expect(el.querySelector('[data-contrasena]')?.textContent?.trim()).toBe(CONTRASENA);
  });

  it('DEC-110: la contraseña no queda en el almacenamiento ni en el DOM tras cerrar', async () => {
    const { el, f } = await autorizar();
    expect(persistido()).not.toContain(CONTRASENA);
    boton(el, 'Ya la anoté, cerrar')!.click();
    await asentar(f);
    expect(el.querySelector('[data-contrasena]')).toBeNull();
    expect(document.body.innerHTML).not.toContain(CONTRASENA);
    expect(document.body.innerHTML).not.toContain(DESCARGA);
    expect(persistido()).not.toContain(CONTRASENA);
    expect(JSON.stringify(guardar.mock.calls)).not.toContain(CONTRASENA);
    expect(abrirBase).not.toHaveBeenCalled();
    expect(el.querySelector('[data-terminado]')).not.toBeNull();
  });

  it('DEC-110: salir de la pantalla la olvida; al volver no está', async () => {
    const primera = await autorizar();
    primera.f.destroy();
    primera.el.remove();
    expect(document.body.innerHTML).not.toContain(CONTRASENA);
    expect(persistido()).not.toContain(CONTRASENA);
    const otra = TestBed.createComponent(AutorizarEquipo);
    await asentar(otra);
    const el = otra.nativeElement as HTMLElement;
    expect(el.querySelector('[data-contrasena]')).toBeNull();
    expect(el.textContent).not.toContain(CONTRASENA);
    expect(el.querySelector('form')).not.toBeNull();
  });

  it('CA-314-02: el 422 muestra el mensaje de código y vacía el campo', async () => {
    const { f, el, ctl, enviar, escribirCodigo } = await montar();
    escribirCodigo('00000000');
    enviar();
    (await esperarPeticion(ctl, RUTA)).flush(
      { codigo: 'syn.activacion.no_valida' },
      { status: 422, statusText: 'x' },
    );
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain(
      'El código no es válido o ya venció. Pide uno nuevo.',
    );
    expect(campoPorEtiqueta(el, 'Código de activación')!.value).toBe('');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('el 429 dice que hubo demasiados intentos', async () => {
    const { f, el, ctl, enviar, escribirCodigo } = await montar();
    escribirCodigo('12345678');
    enviar();
    (await esperarPeticion(ctl, RUTA)).flush(null, { status: 429, statusText: 'x' });
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain(
      'Hubo demasiados intentos. Espera 15 minutos y vuelve a probar.',
    );
  });

  it.each(['https://ajeno.ejemplo/equipo.p12', `${API}/syn/activacion/movilx`, 'javascript:x()'])(
    'una descarga que no es la de esta API no se ofrece (%s)',
    async (descarga) => {
      const { f, el, ctl, enviar, escribirCodigo } = await montar();
      escribirCodigo('12345678');
      enviar();
      (await esperarPeticion(ctl, RUTA)).flush({ ...RESPUESTA, descarga });
      await asentar(f);
      expect(el.querySelector('a')).toBeNull();
      expect(el.querySelector('[data-contrasena]')).toBeNull();
      expect(el.querySelector('[data-error]')).not.toBeNull();
    },
  );

  it('el campo del código se declara como código de un solo uso', async () => {
    const { el } = await montar();
    expect(campoPorEtiqueta(el, 'Código de activación')!.getAttribute('autocomplete')).toBe(
      'one-time-code',
    );
  });

  it('sin red avisa y no muestra contraseña', async () => {
    const { f, el, ctl, enviar, escribirCodigo } = await montar();
    escribirCodigo('12345678');
    enviar();
    (await esperarPeticion(ctl, RUTA)).error(new ProgressEvent('error'), { status: 0 });
    await asentar(f);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.querySelector('[data-contrasena]')).toBeNull();
  });

  it('un código incompleto no sale; Enter doble sale una sola vez', async () => {
    const { f, el, ctl, enviar, escribirCodigo } = await montar();
    escribirCodigo('1234');
    enviar();
    await asentar(f);
    ctl.expectNone(RUTA);
    expect(el.textContent).toContain('Escribe el código de 8 dígitos');
    escribirCodigo('12345678');
    enviar();
    enviar();
    const todas = ctl.match(RUTA);
    expect(todas).toHaveLength(1);
    todas[0].flush(RESPUESTA);
    await asentar(f);
  });

  it.each([UA_WINDOWS, UA_MAC])('en una PC explica el guion y no pide código (%#)', async (ua) => {
    const { el, ctl } = await montar(ua);
    expect(el.querySelector('[data-en-pc]')?.textContent).toContain('Autorizar equipo');
    expect(el.querySelector('input')).toBeNull();
    ctl.expectNone(RUTA);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it.each([UA_ANDROID_SAMSUNG, UA_ANDROID_FIREFOX])(
    'Android fuera de Chrome: no deja seguir y ofrece copiar la dirección (%#)',
    async (ua) => {
      const copiar = vi.fn().mockResolvedValue(undefined);
      vi.stubGlobal('navigator', { userAgent: ua, clipboard: { writeText: copiar } });
      const { el, f, ctl } = await montar(ua);
      expect(el.querySelector('[data-otro-navegador]')?.textContent).toContain(
        'Abre esta página en Chrome para autorizar este equipo',
      );
      expect(el.querySelector('input')).toBeNull();
      expect(el.querySelector('form')).toBeNull();
      boton(el, 'Copiar dirección')!.click();
      await asentar(f);
      expect(copiar).toHaveBeenCalledWith(new URL('autorizar-equipo', document.baseURI).href);
      expect(el.querySelector('[data-copia]')?.textContent).toContain('Dirección copiada.');
      ctl.expectNone(RUTA);
      expect(await violacionesAxe(el)).toEqual([]);
    },
  );

  it.each([UA_IPHONE_CHROME, UA_IPHONE_DENTRO_DE_APP])(
    'iPhone en otro navegador: avisa y no gasta el código (%#)',
    async (ua) => {
      const { el } = await montar(ua);
      expect(el.querySelector('[data-otro-navegador]')?.textContent).toContain(
        'En este iPhone el sistema se abre con Safari.',
      );
      expect(el.querySelector('input')).toBeNull();
      expect(await violacionesAxe(el)).toEqual([]);
    },
  );
});

describe('Autorizar equipo: detección y ruta (IT-855)', () => {
  it('un iPad que se presenta como Mac se reconoce por la pantalla táctil', () => {
    expect(detectarEquipo({ userAgent: UA_MAC, maxTouchPoints: 5 })).toEqual({
      tipo: 'movil',
      plataforma: 'ios',
      otroNavegador: false,
    });
    expect(detectarEquipo({ userAgent: UA_MAC, maxTouchPoints: 0 })).toEqual({ tipo: 'pc' });
  });

  it.each([true, false])('la ruta solo existe con la bandera `pcConParDeClaves` (%s)', (activa) => {
    configurar([], { banderas: { pcConParDeClaves: activa } });
    const ruta = routes.find((r) => r.path === 'autorizar-equipo')!;
    const coincide = ruta.canMatch![0] as CanMatchFn;
    expect(TestBed.runInInjectionContext(() => coincide(ruta, [], {} as never))).toBe(activa);
  });
});
