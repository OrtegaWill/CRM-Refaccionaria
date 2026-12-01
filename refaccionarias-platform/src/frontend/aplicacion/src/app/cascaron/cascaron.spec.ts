import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import {
  AtajosServicio,
  CapturaServicio,
  ConexionServicio,
  MENSAJE_CAMBIO_POR_ADMINISTRADOR,
  MENSAJE_CREDENCIALES,
  SesionServicio,
  TemaServicio,
} from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, conSesion, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { Cascaron } from './cascaron';
import { MENU_ESTATICO_PENDIENTE_DE_PERMISOS, SECCIONES } from './menu';

@Component({ template: '<label for="cap">Observaciones</label><input id="cap" />' })
class Captura {}

function textoDeEstilos(): string {
  return Array.from(document.querySelectorAll('style'))
    .map((s) => s.textContent ?? '')
    .join('\n');
}

const SALUD = `${API}/core/salud`;
const OK = { estado: 'ok', servidor: 'ok', baseDatos: 'ok' };
const tick = () => new Promise((r) => setTimeout(r));

async function montar() {
  const ctl = configurar([
    { path: 'captura', component: Captura },
    { path: '**', component: Captura },
  ]);
  await conSesion(ctl);
  const f = TestBed.createComponent(Cascaron);
  f.detectChanges();
  const el: HTMLElement = f.nativeElement;
  const conexion = TestBed.inject(ConexionServicio);
  const dialogo = () =>
    document.querySelector('.cdk-overlay-container [role="dialog"]') as HTMLElement | null;
  const pulsar = (key: string, init: KeyboardEventInit = {}) => {
    const e = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    (document.activeElement ?? document.body).dispatchEvent(e);
    f.detectChanges();
    return e;
  };
  return { f, el, ctl, conexion, dialogo, pulsar };
}

/** IT-002, criterio 9, y IT-012: estructura del cascarón. */
describe('Cascaron (IT-002, T4, criterio 9; IT-012)', () => {
  afterEach(limpiar);

  it('tiene los landmarks header, nav, main y footer, uno de cada uno', async () => {
    const { el } = await montar();
    for (const etiqueta of ['header', 'nav', 'main', 'footer']) {
      expect(el.querySelectorAll(etiqueta), etiqueta).toHaveLength(1);
    }
    expect(el.querySelector('nav')?.getAttribute('aria-label')).toBe('Navegación principal');
  });

  it('el área de trabajo contiene la salida de rutas', async () => {
    const { el } = await montar();
    expect(el.querySelector('main router-outlet')).not.toBeNull();
  });

  it('usa las medidas de estructura de los tokens y ningún valor suelto', async () => {
    await montar();
    const css = textoDeEstilos();
    expect(css).toMatch(/height:\s*var\(--topbar-height\)/);
    expect(css).toMatch(/width:\s*var\(--rail-width\)/);
    expect(css).toMatch(/height:\s*var\(--statusbar-height\)/);
    expect(css).toMatch(/grid-template-columns:\s*var\(--rail-width\)/);
  });

  it('el botón de tema tiene nombre accesible y cambia el tema', async () => {
    const { f, el } = await montar();
    const boton = el.querySelector(
      'header button[aria-label^="Cambiar a tema"]',
    ) as HTMLButtonElement;
    expect(boton.getAttribute('aria-label')).toBe('Cambiar a tema oscuro');
    boton.click();
    f.detectChanges();
    expect(TestBed.inject(TemaServicio).tema()).toBe('oscuro');
    expect(boton.getAttribute('aria-label')).toBe('Cambiar a tema claro');
    TestBed.inject(TemaServicio).establecer('claro');
  });

  it('muestra el usuario de la sesión y «Cerrar sesión» la cierra', async () => {
    const { f, el, ctl } = await montar();
    expect(el.querySelector('.usuario-nombre')?.textContent).toBe('ana');
    (el.querySelector('button[aria-label="Cerrar sesión"]') as HTMLButtonElement).click();
    f.detectChanges();
    expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
    ctl.expectOne((r) => r.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
  });

  describe('riel: menú estático, marcado como pendiente de GET /core/sesiones/permisos', () => {
    it('trae las siete secciones del riel de §6, como enlaces, y está marcado como pendiente', async () => {
      const { el } = await montar();
      const enlaces = Array.from(el.querySelectorAll('nav a'));
      expect(enlaces.map((a) => a.textContent?.trim())).toEqual(SECCIONES.map((s) => s.titulo));
      expect(enlaces.map((a) => a.getAttribute('href'))).toEqual(SECCIONES.map((s) => s.ruta));
      expect(MENU_ESTATICO_PENDIENTE_DE_PERMISOS).toBe(true);
      expect(el.querySelector('nav')?.getAttribute('data-menu')).toBe(
        'estatico-pendiente-de-permisos',
      );
    });

    it('la sección activa lleva aria-current', async () => {
      const { f, el } = await montar();
      await TestBed.inject(Router).navigateByUrl('/caja');
      f.detectChanges();
      const activa = el.querySelector('nav a[aria-current="page"]');
      expect(activa?.textContent?.trim()).toBe('Caja');
    });
  });

  describe('indicador de conexión (§8)', () => {
    const estados = async (m: Awaited<ReturnType<typeof montar>>) => {
      const insignia = () => m.el.querySelector('[data-conexion]');
      return {
        texto: () => insignia()?.textContent?.trim(),
        tono: () => insignia()?.getAttribute('data-tono'),
      };
    };

    it('antes de saber nada dice «Verificando conexión»', async () => {
      const m = await montar();
      const i = await estados(m);
      expect(i.texto()).toBe('Verificando conexión');
      expect(i.tono()).toBe('neutra');
    });

    it('en línea: verde y sin aviso', async () => {
      const m = await montar();
      m.conexion.iniciar();
      m.ctl.expectOne(SALUD).flush(OK);
      await tick();
      m.f.detectChanges();
      const i = await estados(m);
      expect([i.texto(), i.tono()]).toEqual(['En línea', 'correcto']);
      expect(m.el.querySelector('[data-conexion-aviso]')).toBeNull();
      m.conexion.detener();
    });

    it('sin servidor de sucursal: rojo, aviso con role=alert que dice que no se cobra y que lo capturado se conserva', async () => {
      const m = await montar();
      m.conexion.iniciar();
      m.ctl.expectOne(SALUD).error(new ProgressEvent('error'));
      await tick();
      m.f.detectChanges();
      const i = await estados(m);
      expect([i.texto(), i.tono()]).toEqual(['Sin servidor de sucursal', 'peligro']);
      const aviso = m.el.querySelector('[data-conexion-aviso]')!;
      expect(aviso.getAttribute('role')).toBe('alert');
      expect(aviso.textContent).toContain('No se puede cobrar');
      expect(aviso.textContent).toContain('se conserva');
      m.conexion.detener();
    });

    it('sin internet con servidor de sucursal: ámbar y aviso que dice que se sigue vendiendo', async () => {
      const m = await montar();
      m.conexion.iniciar();
      m.ctl.expectOne(SALUD).flush(OK);
      await tick();
      vi.spyOn(window.navigator, 'onLine', 'get').mockReturnValue(false);
      window.dispatchEvent(new Event('offline'));
      m.ctl.expectOne(SALUD).flush(OK);
      await tick();
      m.f.detectChanges();
      const i = await estados(m);
      expect([i.texto(), i.tono()]).toEqual(['Sin internet', 'advertencia']);
      expect(m.el.querySelector('[data-conexion-aviso]')?.textContent).toContain(
        'seguir vendiendo',
      );
      m.conexion.detener();
      vi.restoreAllMocks();
    });

    it('sincronizando (azul) y error de sincronización (rojo)', async () => {
      const m = await montar();
      m.conexion.iniciar();
      m.ctl.expectOne(SALUD).flush(OK);
      await tick();
      m.conexion.reportarSincronizacion('sincronizando', 3);
      m.f.detectChanges();
      let i = await estados(m);
      expect([i.texto(), i.tono()]).toEqual(['Sincronizando', 'informacion']);
      m.conexion.reportarSincronizacion('error', 3);
      m.f.detectChanges();
      i = await estados(m);
      expect([i.texto(), i.tono()]).toEqual(['Error de sincronización', 'peligro']);
      expect(m.el.querySelector('[data-conexion-aviso]')?.textContent).toContain('3 pendientes');
      m.conexion.detener();
    });
  });

  describe('Ctrl K y la paleta de comandos', () => {
    it('Ctrl K abre la paleta como diálogo con título; Esc la cierra y devuelve el foco', async () => {
      const { f, el, dialogo, pulsar } = await montar();
      const boton = el.querySelector('header button') as HTMLButtonElement;
      boton.focus();
      expect(pulsar('k', { ctrlKey: true }).defaultPrevented).toBe(true);
      await tick();
      f.detectChanges();
      const d = dialogo()!;
      expect(d).not.toBeNull();
      expect(d.textContent).toContain('Paleta de comandos');
      expect(d.querySelector('input[role="combobox"]')).not.toBeNull();
      expect(d.contains(document.activeElement)).toBe(true);
      pulsar('Escape');
      await tick();
      expect(dialogo()).toBeNull();
    });

    it('con la paleta abierta, Ctrl K la cierra (alcance de diálogo) y no abre otra encima', async () => {
      const { dialogo, pulsar } = await montar();
      pulsar('k', { ctrlKey: true });
      await tick();
      pulsar('k', { ctrlKey: true });
      await tick();
      expect(dialogo()).toBeNull();
      pulsar('k', { ctrlKey: true });
      await tick();
      expect(document.querySelectorAll('.cdk-overlay-container [role="dialog"]')).toHaveLength(1);
    });

    it('escribir filtra sin importar acentos ni mayúsculas, y Enter lleva a la sección', async () => {
      const { f, dialogo, pulsar } = await montar();
      const router = TestBed.inject(Router);
      const ir = vi.spyOn(router, 'navigateByUrl');
      pulsar('k', { ctrlKey: true });
      await tick();
      const entrada = dialogo()!.querySelector('input') as HTMLInputElement;
      entrada.value = 'CATALOGO';
      entrada.dispatchEvent(new Event('input'));
      f.detectChanges();
      const opciones = Array.from(dialogo()!.querySelectorAll('[role="option"]'));
      expect(opciones.map((o) => o.querySelector('.titulo')?.textContent)).toEqual(['Catálogo']);
      expect(entrada.getAttribute('aria-activedescendant')).toBe(opciones[0].id);
      pulsar('Enter');
      await tick();
      expect(ir).toHaveBeenCalledWith('/catalogo');
      expect(dialogo()).toBeNull();
    });

    it('las flechas mueven la opción activa y dan la vuelta', async () => {
      const { f, dialogo, pulsar } = await montar();
      pulsar('k', { ctrlKey: true });
      await tick();
      const activa = () =>
        dialogo()!.querySelector('[role="option"][aria-selected="true"] .titulo')?.textContent;
      expect(activa()).toBe('Venta');
      pulsar('ArrowDown');
      f.detectChanges();
      expect(activa()).toBe('Ventas');
      pulsar('ArrowUp');
      pulsar('ArrowUp');
      f.detectChanges();
      expect(activa()).toBe('Cerrar sesión');
    });

    it('sin coincidencias lo dice, y Enter no hace nada', async () => {
      const { f, dialogo, pulsar } = await montar();
      pulsar('k', { ctrlKey: true });
      await tick();
      const entrada = dialogo()!.querySelector('input') as HTMLInputElement;
      entrada.value = 'zzzz';
      entrada.dispatchEvent(new Event('input'));
      f.detectChanges();
      expect(dialogo()!.querySelector('[role="status"]')?.textContent).toContain('No hay comandos');
      expect(entrada.hasAttribute('aria-activedescendant')).toBe(false);
      pulsar('Enter');
      await tick();
      expect(dialogo()).not.toBeNull();
    });

    it('el comando «Cerrar sesión» de la paleta cierra la sesión', async () => {
      const { f, ctl, dialogo, pulsar } = await montar();
      pulsar('k', { ctrlKey: true });
      await tick();
      const entrada = dialogo()!.querySelector('input') as HTMLInputElement;
      entrada.value = 'cerrar sesion';
      entrada.dispatchEvent(new Event('input'));
      f.detectChanges();
      pulsar('Enter');
      await tick();
      expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
      ctl.expectOne((r) => r.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
    });

    it('la barra de estado muestra los atajos vigentes: Ctrl K, y los de la pantalla que se registren', async () => {
      const { f, el } = await montar();
      const texto = () => el.querySelector('footer')?.textContent?.replace(/\s+/g, ' ').trim();
      expect(texto()).toBe('Ctrl K Comandos');
      const baja = TestBed.inject(AtajosServicio).registrar({
        tecla: 'F9',
        alcance: 'pantalla',
        descripcion: 'Cobrar',
        accion: () => undefined,
      });
      f.detectChanges();
      expect(texto()).toBe('Ctrl K Comandos F9 Cobrar');
      baja();
      f.detectChanges();
      expect(texto()).toBe('Ctrl K Comandos');
    });

    it('la entrada de la paleta tiene una etiqueta enlazada por for/id (no solo marcador)', async () => {
      const { dialogo, pulsar } = await montar();
      pulsar('k', { ctrlKey: true });
      await tick();
      const entrada = dialogo()!.querySelector('input') as HTMLInputElement;
      const etiqueta = dialogo()!.querySelector(`label[for="${entrada.id}"]`);
      expect(etiqueta?.textContent).toContain('Escribe el nombre de un comando');
    });

    it('axe: el cascarón y la paleta abierta, sin violaciones', async () => {
      const { f, el, pulsar } = await montar();
      expect(await violacionesAxe(el)).toEqual([]);
      pulsar('k', { ctrlKey: true });
      await tick();
      f.detectChanges();
      expect(await violacionesAxe(document.querySelector('.cdk-overlay-container')!)).toEqual([]);
    });
  });

  describe('bloqueo de pantalla (CP-CORE-53)', () => {
    async function conCaptura() {
      const m = await montar();
      await TestBed.inject(Router).navigateByUrl('/captura');
      m.f.detectChanges();
      const entrada = m.el.querySelector('main input') as HTMLInputElement;
      entrada.focus();
      entrada.value = 'Cliente pidió factura';
      entrada.dispatchEvent(new Event('input'));
      return { ...m, entrada };
    }

    it('al bloquear pide la contraseña y deja intacto lo capturado; lo de abajo queda inert', async () => {
      const { f, el, entrada } = await conCaptura();
      TestBed.inject(SesionServicio).bloquear();
      f.detectChanges();
      const bloqueo = el.querySelector('app-pantalla-bloqueo [role="dialog"]')!;
      expect(bloqueo.getAttribute('aria-modal')).toBe('true');
      expect(bloqueo.textContent).toContain('Pantalla bloqueada');
      expect(bloqueo.querySelector('input[type="password"]')).not.toBeNull();
      expect(document.activeElement).toBe(bloqueo.querySelector('input'));
      for (const zona of ['header', 'nav', 'main', 'footer']) {
        expect(el.querySelector(zona)?.hasAttribute('inert'), zona).toBe(true);
      }
      expect(el.querySelector('main input')).toBe(entrada);
      expect(entrada.value).toBe('Cliente pidió factura');
    });

    it('con el bloqueo puesto, Ctrl K no abre nada', async () => {
      const { f, dialogo, pulsar } = await conCaptura();
      TestBed.inject(SesionServicio).bloquear();
      f.detectChanges();
      expect(pulsar('k', { ctrlKey: true }).defaultPrevented).toBe(false);
      await tick();
      expect(dialogo()).toBeNull();
    });

    it('con contraseña mala sigue bloqueada, con el mismo mensaje del inicio de sesión', async () => {
      const { f, el, ctl } = await conCaptura();
      TestBed.inject(SesionServicio).bloquear();
      f.detectChanges();
      const campo = el.querySelector('app-pantalla-bloqueo input') as HTMLInputElement;
      campo.value = 'mala';
      campo.dispatchEvent(new Event('input'));
      el.querySelector('app-pantalla-bloqueo form')!.dispatchEvent(
        new Event('submit', { cancelable: true }),
      );
      ctl.expectOne(`${API}/core/sesiones`).flush({}, { status: 401, statusText: 'x' });
      await tick();
      f.detectChanges();
      expect(el.querySelector('app-pantalla-bloqueo ui-aviso')?.textContent?.trim()).toBe(
        MENSAJE_CREDENCIALES,
      );
      expect(TestBed.inject(SesionServicio).estado()).toBe('bloqueada');
    });

    it('con la contraseña correcta desbloquea: el mismo campo, el mismo texto y el foco donde estaba', async () => {
      const { f, el, ctl, entrada, dialogo, pulsar } = await conCaptura();
      TestBed.inject(SesionServicio).bloquear();
      f.detectChanges();
      const campo = el.querySelector('app-pantalla-bloqueo input') as HTMLInputElement;
      campo.value = 'secreta-123';
      campo.dispatchEvent(new Event('input'));
      el.querySelector('app-pantalla-bloqueo form')!.dispatchEvent(
        new Event('submit', { cancelable: true }),
      );
      ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
      await tick();
      f.detectChanges();
      ctl.expectOne((r) => r.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
      expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
      expect(el.querySelector('app-pantalla-bloqueo')).toBeNull();
      expect(el.querySelector('main input')).toBe(entrada);
      expect(entrada.value).toBe('Cliente pidió factura');
      expect(document.activeElement).toBe(entrada);
      expect(el.querySelector('main')?.hasAttribute('inert')).toBe(false);
      pulsar('k', { ctrlKey: true });
      await tick();
      expect(dialogo()).not.toBeNull();
    });

    it('un diálogo abierto también queda inert mientras dura el bloqueo', async () => {
      const { f, pulsar } = await conCaptura();
      pulsar('k', { ctrlKey: true });
      await tick();
      TestBed.inject(SesionServicio).bloquear();
      f.detectChanges();
      expect(document.querySelector('.cdk-overlay-container')?.hasAttribute('inert')).toBe(true);
      TestBed.inject(SesionServicio).cerrarLocal('usuario');
    });

    it('axe: la pantalla de bloqueo, sin violaciones', async () => {
      const { f, el } = await conCaptura();
      TestBed.inject(SesionServicio).bloquear();
      f.detectChanges();
      expect(await violacionesAxe(el.querySelector('app-pantalla-bloqueo')!)).toEqual([]);
    });
  });

  describe('reautenticación sin perder lo capturado (IT-013; DEC-088 a)', () => {
    async function venciendo() {
      const m = await montar();
      await TestBed.inject(Router).navigateByUrl('/captura');
      m.f.detectChanges();
      const entrada = m.el.querySelector('main input') as HTMLInputElement;
      entrada.focus();
      entrada.value = 'Venta en curso: 3 balatas';
      entrada.dispatchEvent(new Event('input'));
      // Una petición cualquiera recibe 401 y la renovación se rechaza: venció la sesión.
      TestBed.inject(HttpClient)
        .get(`${API}/core/avisos`)
        .subscribe({ error: () => undefined });
      m.ctl.expectOne(`${API}/core/avisos`).flush(null, { status: 401, statusText: 'x' });
      await tick();
      m.ctl.expectOne(`${API}/core/sesiones/renovar`).flush({}, { status: 401, statusText: 'x' });
      await tick();
      m.f.detectChanges();
      return { ...m, entrada };
    }
    const escribirYEnviar = (f: { detectChanges(): void }, el: HTMLElement, texto: string) => {
      const campo = el.querySelector('app-pantalla-bloqueo input') as HTMLInputElement;
      campo.value = texto;
      campo.dispatchEvent(new Event('input'));
      f.detectChanges();
      el.querySelector('app-pantalla-bloqueo form')!.dispatchEvent(
        new Event('submit', { cancelable: true }),
      );
    };

    it('criterio 2: un 401 sin renovación pide la contraseña; el campo, lo escrito y las zonas siguen, inert', async () => {
      const { el, entrada } = await venciendo();
      const sesion = TestBed.inject(SesionServicio);
      expect(sesion.estado()).toBe('reautenticacion');
      const pantalla = el.querySelector('app-pantalla-bloqueo [role="dialog"]')!;
      expect(pantalla.textContent).toContain('Tu sesión terminó');
      expect(pantalla.getAttribute('aria-modal')).toBe('true');
      expect(document.activeElement).toBe(pantalla.querySelector('input'));
      for (const zona of ['header', 'nav', 'main', 'footer']) {
        expect(el.querySelector(zona)?.hasAttribute('inert'), zona).toBe(true);
      }
      expect(el.querySelector('main input')).toBe(entrada);
      expect(entrada.value).toBe('Venta en curso: 3 balatas');
    });

    it('criterio 2: la contraseña mala mantiene la pantalla con el mensaje uniforme', async () => {
      const { f, el, ctl } = await venciendo();
      escribirYEnviar(f, el, 'mala');
      ctl.expectOne(`${API}/core/sesiones`).flush({}, { status: 401, statusText: 'x' });
      await tick();
      f.detectChanges();
      expect(el.querySelector('app-pantalla-bloqueo ui-aviso')?.textContent?.trim()).toBe(
        MENSAJE_CREDENCIALES,
      );
      expect(TestBed.inject(SesionServicio).estado()).toBe('reautenticacion');
      expect((el.querySelector('app-pantalla-bloqueo input') as HTMLInputElement).value).toBe('');
    });

    it('criterio 3: la contraseña correcta devuelve al trabajo, con el mismo campo, el mismo texto y el foco', async () => {
      const { f, el, ctl, entrada, dialogo, pulsar } = await venciendo();
      escribirYEnviar(f, el, 'secreta-123');
      const nueva = ctl.expectOne(`${API}/core/sesiones`);
      expect(nueva.request.body).toEqual({ nombreAcceso: 'ana', contrasena: 'secreta-123' });
      nueva.flush(respuestaDeInicio(2));
      await tick();
      f.detectChanges();
      ctl.expectNone((r) => r.method === 'DELETE');
      expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
      expect(el.querySelector('app-pantalla-bloqueo')).toBeNull();
      expect(el.querySelector('main input')).toBe(entrada);
      expect(entrada.value).toBe('Venta en curso: 3 balatas');
      expect(document.activeElement).toBe(entrada);
      expect(el.querySelector('main')?.hasAttribute('inert')).toBe(false);
      pulsar('k', { ctrlKey: true });
      await tick();
      expect(dialogo()).not.toBeNull();
    });

    it('con la pantalla de reautenticación puesta, Ctrl K no abre nada', async () => {
      const { pulsar, dialogo } = await venciendo();
      expect(pulsar('k', { ctrlKey: true }).defaultPrevented).toBe(false);
      await tick();
      expect(dialogo()).toBeNull();
    });

    it('si vence estando bloqueada, es la misma pantalla con otro texto: no se pierde el foco previo', async () => {
      const { f, el, entrada } = await venciendo();
      TestBed.inject(SesionServicio).bloquear(); // ya vencida: no hace nada
      f.detectChanges();
      expect(TestBed.inject(SesionServicio).estado()).toBe('reautenticacion');
      expect(el.querySelectorAll('app-pantalla-bloqueo')).toHaveLength(1);
      expect(entrada.value).toBe('Venta en curso: 3 balatas');
    });

    it('vencer desde el bloqueo conserva la instancia de la pantalla', async () => {
      const { f, el } = await montar();
      const sesion = TestBed.inject(SesionServicio);
      sesion.bloquear();
      f.detectChanges();
      const antes = el.querySelector('app-pantalla-bloqueo');
      expect(antes?.textContent).toContain('Pantalla bloqueada');
      sesion.vencer();
      f.detectChanges();
      expect(el.querySelector('app-pantalla-bloqueo')).toBe(antes);
      expect(antes?.textContent).toContain('Tu sesión terminó');
    });

    it('axe: la pantalla de reautenticación, sin violaciones', async () => {
      const { el } = await venciendo();
      expect(await violacionesAxe(el.querySelector('app-pantalla-bloqueo')!)).toEqual([]);
    });
  });

  describe('cierre de sesión explícito (IT-013, criterio 4)', () => {
    async function conCaptura(hay: boolean) {
      const m = await montar();
      await TestBed.inject(Router).navigateByUrl('/captura');
      m.f.detectChanges();
      const entrada = m.el.querySelector('main input') as HTMLInputElement;
      entrada.value = 'Cliente pidió factura';
      entrada.dispatchEvent(new Event('input'));
      TestBed.inject(CapturaServicio).registrar(() => hay && entrada.value !== '');
      const salir = m.el.querySelector(
        'header button[aria-label="Cerrar sesión"]',
      ) as HTMLButtonElement;
      return { ...m, entrada, salir };
    }
    const confirmacion = (el: HTMLElement) =>
      el.querySelector('app-confirmar-cierre [role="alertdialog"]') as HTMLElement | null;

    it('con captura pregunta antes de cerrar; seguir trabajando no pierde nada y devuelve el foco', async () => {
      const { f, el, entrada, salir } = await conCaptura(true);
      salir.focus();
      salir.click();
      f.detectChanges();
      const c = confirmacion(el)!;
      expect(c).not.toBeNull();
      expect(c.getAttribute('aria-modal')).toBe('true');
      expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
      expect(document.activeElement?.textContent?.trim()).toBe('Seguir trabajando');
      expect(el.querySelector('main')?.hasAttribute('inert')).toBe(true);
      (document.activeElement as HTMLElement).click();
      f.detectChanges();
      await tick();
      f.detectChanges();
      expect(confirmacion(el)).toBeNull();
      expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
      expect(el.querySelector('main input')).toBe(entrada);
      expect(entrada.value).toBe('Cliente pidió factura');
      expect(el.querySelector('main')?.hasAttribute('inert')).toBe(false);
      expect(document.activeElement).toBe(salir);
    });

    it('Esc cancela la confirmación', async () => {
      const { f, el, salir } = await conCaptura(true);
      salir.click();
      f.detectChanges();
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
      f.detectChanges();
      expect(confirmacion(el)).toBeNull();
      expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
    });

    it('confirmar descarta lo capturado: se cierra la sesión', async () => {
      const { f, el, ctl, salir } = await conCaptura(true);
      salir.click();
      f.detectChanges();
      const botones = Array.from(confirmacion(el)!.querySelectorAll('button'));
      botones.find((b) => b.textContent?.includes('descartar'))!.click();
      f.detectChanges();
      expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
      ctl.expectOne((r) => r.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
    });

    it('sin captura no pregunta: cierra de inmediato', async () => {
      const { f, el, ctl, salir } = await conCaptura(false);
      salir.click();
      f.detectChanges();
      expect(confirmacion(el)).toBeNull();
      expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
      ctl.expectOne((r) => r.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
    });

    it('desde la pantalla de sesión vencida también pregunta, y seguir trabajando la conserva', async () => {
      const { f, el, entrada } = await conCaptura(true);
      TestBed.inject(SesionServicio).vencer();
      f.detectChanges();
      const cerrar = Array.from(el.querySelectorAll('app-pantalla-bloqueo button')).find((b) =>
        b.textContent?.includes('Cerrar sesión'),
      ) as HTMLButtonElement;
      cerrar.click();
      f.detectChanges();
      expect(confirmacion(el)).not.toBeNull();
      expect(el.querySelector('app-pantalla-bloqueo')?.hasAttribute('inert')).toBe(true);
      (confirmacion(el)!.querySelector('button') as HTMLButtonElement).click();
      f.detectChanges();
      expect(TestBed.inject(SesionServicio).estado()).toBe('reautenticacion');
      expect(el.querySelector('app-pantalla-bloqueo')?.hasAttribute('inert')).toBe(false);
      expect(entrada.value).toBe('Cliente pidió factura');
    });

    it('axe: la confirmación, sin violaciones', async () => {
      const { f, el, salir } = await conCaptura(true);
      salir.click();
      f.detectChanges();
      expect(await violacionesAxe(confirmacion(el)!)).toEqual([]);
    });
  });

  describe('cambio de contraseña obligatorio (IT-013, criterio 5)', () => {
    async function conCambio(entorno: Record<string, unknown> = {}) {
      const ctl = configurar([{ path: '**', component: Captura }], entorno);
      const p = TestBed.inject(SesionServicio).iniciar('ana', 'provisional');
      ctl
        .expectOne(`${API}/core/sesiones`)
        .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
      await p;
      const f = TestBed.createComponent(Cascaron);
      f.detectChanges();
      await tick();
      f.detectChanges();
      return { f, el: f.nativeElement as HTMLElement, ctl };
    }
    const enviar = (el: HTMLElement, nueva: string, repetida = nueva) => {
      const campos = el.querySelectorAll<HTMLInputElement>('app-cambio-contrasena input');
      campos[0].value = nueva;
      campos[0].dispatchEvent(new Event('input'));
      campos[1].value = repetida;
      campos[1].dispatchEvent(new Event('input'));
      el.querySelector('app-cambio-contrasena form')!.dispatchEvent(
        new Event('submit', { cancelable: true }),
      );
    };

    it('con debeCambiarContrasena se muestra la pantalla y se bloquea el resto', async () => {
      const { el } = await conCambio();
      const pantalla = el.querySelector('app-cambio-contrasena [role="dialog"]')!;
      expect(pantalla).not.toBeNull();
      expect(pantalla.getAttribute('aria-modal')).toBe('true');
      expect(pantalla.textContent).toContain('Cambia tu contraseña');
      for (const zona of ['header', 'nav', 'main', 'footer']) {
        expect(el.querySelector(zona)?.hasAttribute('inert'), zona).toBe(true);
      }
      expect(pantalla.contains(document.activeElement)).toBe(true);
    });

    it('con la bandera apagada no hay formulario ni llamada: dice que el administrador debe cambiarla', async () => {
      const { el, ctl } = await conCambio();
      expect(el.querySelector('app-cambio-contrasena input')).toBeNull();
      expect(el.querySelector('app-cambio-contrasena [data-sin-ruta]')?.textContent).toContain(
        MENSAJE_CAMBIO_POR_ADMINISTRADOR,
      );
      ctl.expectNone(() => true);
    });

    it('sin la bandera de cambio, una sesión normal no muestra la pantalla', async () => {
      const { el } = await montar();
      expect(el.querySelector('app-cambio-contrasena')).toBeNull();
    });

    it('con la bandera encendida valida de 4 a 8 caracteres en el cliente, sin llamar al servidor', async () => {
      const { f, el, ctl } = await conCambio({ cambioContrasenaHabilitado: true });
      for (const mala of ['abc', 'abcdefghi']) {
        enviar(el, mala);
        await tick();
        f.detectChanges();
        expect(el.querySelector('app-cambio-contrasena [role="alert"]')?.textContent).toContain(
          'de 4 a 8 caracteres',
        );
      }
      enviar(el, 'abcd', 'abce');
      await tick();
      f.detectChanges();
      expect(el.querySelector('app-cambio-contrasena [role="alert"]')?.textContent).toContain(
        'iguales',
      );
      ctl.expectNone(() => true);
    });

    it('con la bandera encendida pero sin ruta publicada, avisa al administrador y no inventa la llamada', async () => {
      const { f, el, ctl } = await conCambio({ cambioContrasenaHabilitado: true });
      enviar(el, 'abcd');
      await tick();
      f.detectChanges();
      expect(el.querySelector('app-cambio-contrasena ui-aviso')?.textContent).toContain(
        MENSAJE_CAMBIO_POR_ADMINISTRADOR,
      );
      ctl.expectNone(() => true);
    });

    it('se puede cerrar la sesión desde la pantalla', async () => {
      const { f, el, ctl } = await conCambio();
      (
        Array.from(el.querySelectorAll('app-cambio-contrasena button')).find((b) =>
          b.textContent?.includes('Cerrar sesión'),
        ) as HTMLButtonElement
      ).click();
      f.detectChanges();
      expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
      ctl.expectOne((r) => r.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
    });

    it('axe: la pantalla de cambio, apagada y encendida, sin violaciones', async () => {
      const apagada = await conCambio();
      expect(await violacionesAxe(apagada.el.querySelector('app-cambio-contrasena')!)).toEqual([]);
      limpiar();
      TestBed.resetTestingModule();
      const encendida = await conCambio({ cambioContrasenaHabilitado: true });
      expect(await violacionesAxe(encendida.el.querySelector('app-cambio-contrasena')!)).toEqual(
        [],
      );
    });
  });

  it('hay una sola región de notificaciones (IT-010: el cascarón la pone una vez)', async () => {
    const { el } = await montar();
    expect(el.querySelectorAll('ui-notificaciones')).toHaveLength(1);
    expect(el.querySelectorAll('ui-notificaciones [aria-live="polite"]')).toHaveLength(1);
  });
});
