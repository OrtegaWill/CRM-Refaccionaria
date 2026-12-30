import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import {
  AtajosServicio,
  CapturaServicio,
  ConexionServicio,
  ComandosServicio,
  MENSAJE_ACCESO_NO_DISPONIBLE,
  MENSAJE_BLOQUEO_TEMPORAL,
  MENSAJE_CONTRASENA_ACTUAL,
  MENSAJE_CONTRASENA_NUEVA,
  MENSAJE_CREDENCIALES,
  MENSAJE_SERVIDOR,
  SesionServicio,
  TemaServicio,
} from '@nucleo';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  conSesion,
  configurar,
  limpiar,
  respuestaDeInicio,
  responderPermisos,
} from '../../pruebas/aplicacion';
import { conBanderas } from '../banderas-instalacion';
import { Cascaron } from './cascaron';
import { SECCIONES } from './menu';
import { routes } from '../app.routes';
import { Inicio } from '../inicio/inicio';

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

async function montar(
  permisos?: { permiso: string; limite: unknown }[],
  entorno: Parameters<typeof configurar>[1] = {},
) {
  const ctl = configurar(
    [
      { path: 'captura', component: Captura },
      { path: '**', component: Captura },
    ],
    entorno,
  );
  await conSesion(ctl, permisos);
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

  it('IT-029: el rótulo de una sección larga («Administración») se parte con guion y no se corta', async () => {
    await montar();
    const css = textoDeEstilos();
    const regla = /\.rotulo[^{]*\{[^}]*\}/.exec(css)?.[0] ?? '';
    expect(regla).toMatch(/hyphens:\s*auto/);
    expect(regla).toMatch(/overflow-wrap:\s*break-word/);
    expect(regla).not.toMatch(/text-overflow|overflow:\s*hidden|white-space:\s*nowrap/);
    expect(document.documentElement.lang || 'es-MX').toMatch(/^es/);
  });

  it('H7: «Administración» se parte con guion en cualquier navegador y el enlace conserva su nombre', async () => {
    const { el } = await montar();
    const enlace = Array.from(el.querySelectorAll<HTMLElement>('nav a')).find(
      (a) => a.getAttribute('href') === '/administracion',
    ) as HTMLElement;
    const rotulo = enlace.querySelector('.rotulo')?.textContent ?? '';
    // Con guiones blandos: se parte «Administra-ción» aunque el navegador no tenga diccionario de guiones.
    expect(rotulo).toContain('\u00AD');
    expect(rotulo.replace(/\u00AD/g, '').trim()).toBe('Administración');
    expect(enlace.getAttribute('aria-label')).toBe('Administración');
    // Una sección corta no lleva guiones.
    const corta = Array.from(el.querySelectorAll('nav a .rotulo')).find((r) =>
      (r.textContent ?? '').includes('Caja'),
    );
    expect(corta?.textContent).not.toContain('\u00AD');
    // El rótulo cabe en el riel: poco relleno a los lados.
    const css = textoDeEstilos();
    expect(/\.secciones[^{]*\{[^}]*padding:\s*var\(--space-1\)/.exec(css)).not.toBeNull();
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

  describe('riel: el menú sale de GET /core/sesiones/permisos (IT-014, criterio 5)', () => {
    const permiso = (nombre: string) => ({ permiso: nombre, limite: null });
    // «Inicio» encabeza el riel siempre que hay secciones (diseño 2026-12); aquí se comparan las secciones por permiso.
    const enlaces = (el: HTMLElement) =>
      Array.from(el.querySelectorAll('nav .secciones li:not([data-inicio-riel]) a')).map((a) =>
        a.textContent?.replace(/\u00AD/g, '').trim(),
      );
    const vacio = (el: HTMLElement) => el.querySelector('nav [data-sin-secciones]');

    it('con un permiso de cada módulo, todas las secciones, como enlaces a sus rutas', async () => {
      const { el } = await montar();
      // IT-057 e IT-061: las secciones con bandera apagada en esta prueba (reportes, seguimiento) no están
      // en el riel: ver `seguimiento.spec.ts`.
      const visibles = SECCIONES.filter((s) => !s.bandera);
      expect(enlaces(el)).toEqual(visibles.map((s) => s.titulo));
      expect(
        Array.from(el.querySelectorAll('nav .secciones li:not([data-inicio-riel]) a')).map((a) =>
          a.getAttribute('href'),
        ),
      ).toEqual(visibles.map((s) => s.ruta));
      // Diseño 2026-12: «Inicio» va primero, hacia la ruta raíz.
      const inicio = el.querySelector('nav [data-inicio-riel] a');
      expect(inicio?.getAttribute('href')).toBe('/');
      expect(inicio?.textContent?.trim()).toBe('Inicio');
      expect(vacio(el)).toBeNull();
      expect(el.querySelector('nav')?.getAttribute('data-menu')).toBe('por-permisos');
    });

    const correspondencias: [string, string[]][] = [
      ['ven.venta.crear', ['Venta', 'Ventas']],
      ['pos.caja.abrir', ['Caja']],
      ['inv.existencia.consultar', ['Existencias']],
      ['com.compra.registrar', ['Compras']],
      ['fin.abono.registrar', ['Crédito']],
      // IT-389: «Taller» tiene bandera, apagada por omisión: se prueba aparte, abajo.
      ['cat.parte.consultar', ['Catálogo']],
      ['ter.cliente.consultar', ['Clientes']],
      ['core.usuario.administrar', ['Administración']],
      // IT-711: quien solo tiene la versión en espera ve Administración (sin bandera).
      ['syn.version.confirmar', ['Administración']],
      // IT-1324 (AC-15): quien solo pide la firma del salto de folios ve Administración.
      ['syn.salto_folios.solicitar', ['Administración']],
    ];
    for (const [nombre, secciones] of correspondencias) {
      it(`el permiso ${nombre} muestra solo ${secciones.join(' y ')}`, async () => {
        const { el } = await montar([permiso(nombre)]);
        expect(enlaces(el)).toEqual(secciones);
        expect(vacio(el)).toBeNull();
      });
    }

    it('el permiso tal.orden.crear solo muestra Taller con la bandera `taller` encendida (IT-389)', async () => {
      const apagada = await montar([permiso('tal.orden.crear')]);
      expect(enlaces(apagada.el)).toEqual([]);
      TestBed.resetTestingModule();
      const { el } = await montar([permiso('tal.orden.crear')], { banderas: { taller: true } });
      expect(enlaces(el)).toEqual(['Taller']);
    });

    it('AC-1123-2: compilado encendido y `banderas.json` que apaga `taller`: sin Taller en el menú', async () => {
      const efectivo = conBanderas(
        { urlApi: API, tokenTerminal: null, banderas: { taller: true } },
        { banderas: { taller: false } },
      );
      expect(efectivo.banderas?.taller).toBe(false);
      const { el } = await montar([permiso('tal.orden.crear')], { banderas: efectivo.banderas });
      expect(enlaces(el)).toEqual([]);
    });

    it('AC-1123-3: una PC de mostrador no ve Taller aunque el usuario tenga permisos `tal.*`', async () => {
      const ctl = configurar([{ path: '**', component: Captura }], { banderas: { taller: true } });
      const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
      ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({
        permisos: [permiso('tal.orden.consultar'), permiso('ter.cliente.consultar')],
        // Los de «mostrador» (DEC-095): sin `tal`.
        modulosDeLaPc: ['aut', 'cat', 'crm', 'fis', 'inv', 'rep', 'ter', 'ven'],
      });
      await Promise.resolve();
      const f = TestBed.createComponent(Cascaron);
      f.detectChanges();
      expect(enlaces(f.nativeElement)).toEqual(['Clientes']);
      ctl.expectNone((r) => r.url.startsWith(`${API}/tal`));
    });

    it('un permiso que no es de un módulo conocido, o que solo se le parece, no abre nada', async () => {
      const { el } = await montar([permiso('venta.x'), permiso('xcore.y'), permiso('core')]);
      expect(enlaces(el)).toEqual([]);
    });

    it('sin secciones disponibles muestra el estado vacío con su texto, una sola vez', async () => {
      const { el } = await montar([]);
      expect(enlaces(el)).toEqual([]);
      expect(el.querySelectorAll('nav [data-sin-secciones]')).toHaveLength(1);
      expect(vacio(el)?.textContent?.trim()).toBe(
        'Todavía no hay secciones disponibles para su usuario',
      );
    });

    it('mientras la consulta no responde no dice que no hay secciones', async () => {
      const ctl = configurar([{ path: '**', component: Captura }]);
      const p = TestBed.inject(SesionServicio).iniciar('ana', 'x');
      ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
      await p;
      const f = TestBed.createComponent(Cascaron);
      f.detectChanges();
      expect(f.nativeElement.querySelector('nav [data-sin-secciones]')).toBeNull();
      expect(f.nativeElement.querySelectorAll('nav a')).toHaveLength(0);
      responderPermisos(ctl, [permiso('ter.cliente.consultar')]);
      await tick();
      f.detectChanges();
      expect(enlaces(f.nativeElement)).toEqual(['Clientes']);
    });

    it('si la consulta falla, el riel queda vacío, con el estado vacío, y se registra el error', async () => {
      const registro = vi.spyOn(console, 'error').mockImplementation(() => undefined);
      const ctl = configurar([{ path: '**', component: Captura }]);
      const p = TestBed.inject(SesionServicio).iniciar('ana', 'x');
      ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush(null, { status: 500, statusText: 'x' });
      const f = TestBed.createComponent(Cascaron);
      await tick();
      f.detectChanges();
      expect(enlaces(f.nativeElement)).toEqual([]);
      expect(vacio(f.nativeElement)).not.toBeNull();
      expect(registro).toHaveBeenCalled();
      registro.mockRestore();
    });

    it('al reautenticar vuelve a consultar y el menú sigue a la respuesta', async () => {
      const { f, el, ctl } = await montar([permiso('ter.cliente.consultar')]);
      const sesion = TestBed.inject(SesionServicio);
      expect(enlaces(el)).toEqual(['Clientes']);
      sesion.vencer();
      f.detectChanges();
      expect(enlaces(el)).toEqual(['Clientes']); // vencida: el menú no parpadea
      const p = sesion.reautenticar('secreta-123');
      ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
      await p;
      responderPermisos(ctl, [permiso('cat.parte.consultar')]);
      await tick();
      f.detectChanges();
      expect(enlaces(el)).toEqual(['Catálogo']);
    });

    it('«Ir a» de la paleta sigue al menú: solo ofrece las secciones permitidas', async () => {
      const { f } = await montar([permiso('core.usuario.administrar')]);
      f.detectChanges();
      const ids = TestBed.inject(ComandosServicio)
        .comandos()
        .map((c) => c.id)
        .filter((id) => id.startsWith('ir.'));
      expect(ids).toEqual(['ir.administracion']);
    });

    it('Administración tiene su ruta, con la página provisional', () => {
      configurar(); // el cierre de cada prueba usa la sesión
      expect(routes.some((r) => r.path === 'administracion')).toBe(true);
    });

    it('los permisos no llegan al navegador: ni almacenamiento ni cookies', async () => {
      await montar();
      expect(JSON.stringify({ ...localStorage, ...sessionStorage }) + document.cookie).not.toMatch(
        /core\.|ven\.|pos\./,
      );
    });

    it('axe: el riel con secciones y el riel con el estado vacío, sin violaciones', async () => {
      const llena = await montar();
      expect(await violacionesAxe(llena.el.querySelector('nav')!)).toEqual([]);
      limpiar();
      TestBed.resetTestingModule();
      const vacia = await montar([]);
      expect(await violacionesAxe(vacia.el.querySelector('nav')!)).toEqual([]);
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
      expect(etiqueta?.textContent).toContain('Escriba el nombre de un comando');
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
      expect(pantalla.textContent).toContain('Su sesión terminó');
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
        MENSAJE_ACCESO_NO_DISPONIBLE,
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
      expect(antes?.textContent).toContain('Su sesión terminó');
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

  describe('terminal revocada (IT-014, criterio 3; DEC-090)', () => {
    const rechazo = { codigo: 'core.sesion.dispositivo_no_autorizado' };
    async function revocada(conCaptura = true) {
      const m = await montar();
      await TestBed.inject(Router).navigateByUrl('/captura');
      m.f.detectChanges();
      const entrada = m.el.querySelector('main input') as HTMLInputElement;
      entrada.focus();
      entrada.value = 'Venta en curso: 3 balatas';
      entrada.dispatchEvent(new Event('input'));
      if (conCaptura) TestBed.inject(CapturaServicio).registrar(() => entrada.value !== '');
      TestBed.inject(HttpClient)
        .get(`${API}/core/avisos`)
        .subscribe({ error: () => undefined });
      m.ctl.expectOne(`${API}/core/avisos`).flush(rechazo, { status: 403, statusText: 'x' });
      await tick();
      m.f.detectChanges();
      return { ...m, entrada };
    }
    const pantalla = (el: HTMLElement) =>
      el.querySelector('app-terminal-no-autorizada [role="dialog"]') as HTMLElement | null;

    it('un 403 de terminal conserva lo capturado, explica y no pide contraseña; lo de abajo queda inert', async () => {
      const { el, entrada } = await revocada();
      expect(TestBed.inject(SesionServicio).estado()).toBe('terminal-no-autorizada');
      const p = pantalla(el)!;
      expect(p).not.toBeNull();
      expect(p.getAttribute('aria-modal')).toBe('true');
      expect(p.textContent).toContain('Esta PC no está autorizada');
      expect(p.textContent).toContain('administrador');
      expect(p.querySelector('input')).toBeNull();
      expect(el.querySelector('app-pantalla-bloqueo')).toBeNull();
      for (const zona of ['header', 'nav', 'main', 'footer']) {
        expect(el.querySelector(zona)?.hasAttribute('inert'), zona).toBe(true);
      }
      expect(el.querySelector('main input')).toBe(entrada);
      expect(entrada.value).toBe('Venta en curso: 3 balatas');
    });

    it('el foco queda dentro de la pantalla, en la única acción: «Cerrar sesión»', async () => {
      const { el } = await revocada();
      const botones = Array.from(pantalla(el)!.querySelectorAll('button'));
      expect(botones.map((b) => b.textContent?.trim())).toEqual(['Cerrar sesión']);
      expect(document.activeElement).toBe(botones[0]);
    });

    it('desde la pantalla bloqueada también: la pantalla de bloqueo se sustituye, no se acumula', async () => {
      const { f, el } = await montar();
      const sesion = TestBed.inject(SesionServicio);
      sesion.bloquear();
      f.detectChanges();
      expect(el.querySelector('app-pantalla-bloqueo')).not.toBeNull();
      sesion.revocarTerminal();
      f.detectChanges();
      expect(el.querySelector('app-pantalla-bloqueo')).toBeNull();
      expect(el.querySelectorAll('app-terminal-no-autorizada')).toHaveLength(1);
    });

    it('con la pantalla puesta, Ctrl K no abre nada', async () => {
      const { pulsar, dialogo } = await revocada();
      expect(pulsar('k', { ctrlKey: true }).defaultPrevented).toBe(false);
      await tick();
      expect(dialogo()).toBeNull();
    });

    it('con captura, «Cerrar sesión» pregunta; seguir trabajando la conserva; descartar sale', async () => {
      const { f, el, ctl, entrada } = await revocada();
      const cerrar = pantalla(el)!.querySelector('button') as HTMLButtonElement;
      cerrar.click();
      f.detectChanges();
      const confirmacion = el.querySelector('app-confirmar-cierre [role="alertdialog"]')!;
      expect(confirmacion).not.toBeNull();
      expect(el.querySelector('app-terminal-no-autorizada')?.hasAttribute('inert')).toBe(true);
      (confirmacion.querySelector('button') as HTMLButtonElement).click(); // Seguir trabajando
      f.detectChanges();
      expect(TestBed.inject(SesionServicio).estado()).toBe('terminal-no-autorizada');
      expect(el.querySelector('app-terminal-no-autorizada')?.hasAttribute('inert')).toBe(false);
      expect(entrada.value).toBe('Venta en curso: 3 balatas');
      pantalla(el)!.querySelector<HTMLButtonElement>('button')!.click();
      f.detectChanges();
      Array.from(el.querySelectorAll('app-confirmar-cierre button'))
        .find((b) => b.textContent?.includes('descartar'))!
        .dispatchEvent(new MouseEvent('click', { bubbles: true }));
      f.detectChanges();
      expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
      ctl.expectNone((r) => r.method === 'DELETE'); // no hay token con qué avisar
    });

    it('sin captura, «Cerrar sesión» sale de inmediato', async () => {
      const { f, el } = await revocada(false);
      pantalla(el)!.querySelector<HTMLButtonElement>('button')!.click();
      f.detectChanges();
      expect(TestBed.inject(SesionServicio).estado()).toBe('sin-sesion');
    });

    it('axe: la pantalla de terminal revocada, sin violaciones', async () => {
      const { el } = await revocada();
      expect(await violacionesAxe(el.querySelector('app-terminal-no-autorizada')!)).toEqual([]);
    });
  });

  describe('sin bloqueo por inactividad (IT-014, criterio 4; DEC-092)', () => {
    it('pasan horas sin actividad y la pantalla no se bloquea; el candado sigue bloqueando', async () => {
      vi.useFakeTimers();
      try {
        const { f, el } = await montar();
        await vi.advanceTimersByTimeAsync(3 * 3_600_000);
        expect(TestBed.inject(SesionServicio).estado()).not.toBe('bloqueada');
        f.detectChanges();
        expect(el.querySelector('app-pantalla-bloqueo')).toBeNull();
        (
          el.querySelector('header button[aria-label="Bloquear pantalla"]') as HTMLButtonElement
        ).click();
        f.detectChanges();
        expect(TestBed.inject(SesionServicio).estado()).toBe('bloqueada');
        expect(el.querySelector('app-pantalla-bloqueo')?.textContent).not.toMatch(/inactividad/i);
      } finally {
        vi.useRealTimers();
        limpiar();
      }
    });
  });

  describe('cambio de contraseña obligatorio (IT-014, criterio 6)', () => {
    async function conCambio() {
      const ctl = configurar([{ path: '**', component: Captura }]);
      const p = TestBed.inject(SesionServicio).iniciar('ana', 'provisional');
      ctl
        .expectOne(`${API}/core/sesiones`)
        .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
      await p;
      responderPermisos(ctl, []);
      const f = TestBed.createComponent(Cascaron);
      f.detectChanges();
      await tick();
      f.detectChanges();
      return { f, el: f.nativeElement as HTMLElement, ctl };
    }
    const enviar = (el: HTMLElement, actual: string, nueva: string, repetida = nueva) => {
      const campos = el.querySelectorAll<HTMLInputElement>('app-cambio-contrasena input');
      [actual, nueva, repetida].forEach((valor, i) => {
        campos[i].value = valor;
        campos[i].dispatchEvent(new Event('input'));
      });
      el.querySelector('app-cambio-contrasena form')!.dispatchEvent(
        new Event('submit', { cancelable: true }),
      );
    };
    const aviso = (el: HTMLElement) =>
      el.querySelector('app-cambio-contrasena [role="alert"]')?.textContent ?? '';

    it('con debeCambiarContrasena se muestra la pantalla, con foco en la contraseña actual, y se bloquea el resto', async () => {
      const { el } = await conCambio();
      const pantalla = el.querySelector('app-cambio-contrasena [role="dialog"]')!;
      expect(pantalla.getAttribute('aria-modal')).toBe('true');
      expect(pantalla.textContent).toContain('Cambie su contraseña');
      for (const zona of ['header', 'nav', 'main', 'footer']) {
        expect(el.querySelector(zona)?.hasAttribute('inert'), zona).toBe(true);
      }
      expect(pantalla.querySelectorAll('input[type="password"]')).toHaveLength(3);
      expect(document.activeElement).toBe(pantalla.querySelector('input'));
    });

    it('sin la bandera de cambio, una sesión normal no muestra la pantalla', async () => {
      const { el } = await montar();
      expect(el.querySelector('app-cambio-contrasena')).toBeNull();
    });

    it('FR-CORE-005 / DEC-085 (IT-019): valida antes de enviar vacías, iguales y el largo de 4 a 8, sin llamar al servidor', async () => {
      const { f, el, ctl } = await conCambio();
      const texto = () => el.querySelector('app-cambio-contrasena')?.textContent ?? '';
      enviar(el, '', 'abcd');
      await tick();
      f.detectChanges();
      expect(texto()).toContain('Escriba su contraseña actual');
      enviar(el, 'provisional', '');
      await tick();
      f.detectChanges();
      expect(texto()).toContain('Escriba la contraseña nueva');
      enviar(el, 'provisional', 'abcd', 'abce');
      await tick();
      f.detectChanges();
      expect(texto()).toContain('iguales');
      for (const larga of ['abc', 'abcdefghi']) {
        enviar(el, 'provisional', larga);
        await tick();
        f.detectChanges();
        expect(texto(), larga).toContain('debe tener de 4 a 8 caracteres');
      }
      ctl.expectNone(() => true);
    });

    it('la pantalla muestra la guía de la política: de 4 a 8, sin el nombre de acceso y no común', async () => {
      const { el } = await conCambio();
      expect(el.querySelector('app-cambio-contrasena')?.textContent).toMatch(
        /De 4 a 8 caracteres, sin su nombre de acceso/,
      );
    });

    for (const valida of ['abcd', 'abcdefgh']) {
      it(`el límite «${valida}» (${valida.length} caracteres) sale al servidor: la guía no bloquea lo permitido`, async () => {
        const { el, ctl } = await conCambio();
        enviar(el, 'provisional', valida);
        expect(ctl.expectOne(`${API}/core/sesiones/contrasena`).request.body).toEqual({
          contrasenaActual: 'provisional',
          contrasenaNueva: valida,
        });
      });
    }

    it('un 403 debe_cambiar_contrasena de cualquier petición abre esta pantalla, sin aviso de permiso', async () => {
      const { f, el, ctl } = await montar();
      TestBed.inject(HttpClient)
        .get(`${API}/core/avisos`)
        .subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/core/avisos`)
        .flush({ codigo: 'core.sesion.debe_cambiar_contrasena' }, { status: 403, statusText: 'x' });
      await tick();
      f.detectChanges();
      expect(el.querySelector('app-cambio-contrasena [role="dialog"]')).not.toBeNull();
      expect(TestBed.inject(NotificacionServicio).actual()).toBeNull();
    });

    it('con 204 libera el cascarón: la pantalla se va, nada queda inert y no se pide otra sesión', async () => {
      const { f, el, ctl } = await conCambio();
      enviar(el, 'provisional', 'abcd');
      const q = ctl.expectOne(`${API}/core/sesiones/contrasena`);
      expect(q.request.body).toEqual({ contrasenaActual: 'provisional', contrasenaNueva: 'abcd' });
      q.flush(null, { status: 204, statusText: 'No Content' });
      await tick();
      f.detectChanges();
      expect(el.querySelector('app-cambio-contrasena')).toBeNull();
      expect(TestBed.inject(SesionServicio).debeCambiarContrasena()).toBe(false);
      expect(TestBed.inject(SesionServicio).estado()).toBe('activa');
      for (const zona of ['header', 'nav', 'main', 'footer']) {
        expect(el.querySelector(zona)?.hasAttribute('inert'), zona).toBe(false);
      }
      // Al terminar el cambio, el cascarón pide el contexto de la sesión (IT-493) y la barra la marca de la
      // instalación (IT-490); nada más se pide.
      ctl
        .expectOne(`${API}/core/sesiones/contexto`)
        .flush({ codigo: 'x' }, { status: 404, statusText: 'x' });
      ctl.expectOne(`${API}/core/instalacion`).flush({ tipo: 'productiva', catalogos: 'cargados' });
      ctl.expectNone(() => true);
    });

    it('IT-1336, AC-1336-2, 3 y 5: con el cambio pendiente el fondo no dice «Cargando»; al cambiarla, el tablero y «Mis pendientes» cargan sin recargar', async () => {
      const ctl = configurar([{ path: '', pathMatch: 'full', component: Inicio }], {
        banderas: { crm: true },
      });
      const sesion = TestBed.inject(SesionServicio);
      const p = sesion.iniciar('ana', 'provisional');
      ctl
        .expectOne(`${API}/core/sesiones`)
        .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
      await p;
      responderPermisos(
        ctl,
        ['ter.tercero.consultar', 'crm.actividad.registrar'].map((permiso) => ({
          permiso,
          limite: null,
        })),
      );
      const f = TestBed.createComponent(Cascaron);
      f.detectChanges();
      await asentar(f);
      await TestBed.inject(Router).navigateByUrl('/');
      await asentar(f);
      const el = f.nativeElement as HTMLElement;
      expect(el.querySelector('app-cambio-contrasena [role="dialog"]')).not.toBeNull();
      expect(el.querySelector('app-tablero-de-inicio')).not.toBeNull();
      expect(el.textContent).not.toContain('Cargando pendientes…');
      expect(el.querySelector('main [data-cargando]')).toBeNull();
      expect(el.querySelector('main [aria-busy="true"]')).toBeNull();
      ctl.expectNone((r) => r.url.includes('/crm') || r.url.endsWith('/core/sesiones/contexto'));
      const cambio = sesion.cambiarContrasena('provisional', 'abcd');
      ctl
        .expectOne(`${API}/core/sesiones/contrasena`)
        .flush(null, { status: 204, statusText: 'No Content' });
      await cambio;
      await asentar(f);
      // El contexto lo piden el cascarón y el tablero; los pendientes, el sondeo y «Mis pendientes».
      for (const q of ctl.match(`${API}/core/sesiones/contexto`))
        q.flush({
          empresa: { nombre: 'Empresa' },
          sucursal: { nombre: 'Matriz', zonaHoraria: 'America/Mexico_City' },
        });
      const pend = ctl.match(`${API}/crm/pendientes`);
      expect(pend.length).toBeGreaterThan(0);
      expect(pend.length).toBeLessThanOrEqual(2);
      for (const q of pend)
        q.flush({
          fecha: '2026-12-30',
          vencidas: 2,
          paraHoy: 1,
          porVencer: 0,
          primeras: [],
          documentos: [],
        });
      await asentar(f);
      ctl.expectOne(`${API}/core/instalacion`).flush({ tipo: 'productiva', catalogos: 'cargados' });
      await asentar(f);
      ctl.expectNone(() => true);

      await asentar(f);
      expect(el.querySelector('app-cambio-contrasena')).toBeNull();
      expect(el.querySelector('[data-vencidas]')?.textContent).toBe('2');
      expect(el.textContent).not.toContain('Cargando pendientes…');
      expect(el.textContent).not.toContain('Revisando…');
      expect(TestBed.inject(NotificacionServicio).actual()).toBeNull();
    });

    const casos422 = [
      ['core.usuario.contrasena_actual_incorrecta', MENSAJE_CONTRASENA_ACTUAL],
      ['core.usuario.bloqueo_temporal', MENSAJE_BLOQUEO_TEMPORAL],
      ['core.datos_invalidos', MENSAJE_CONTRASENA_NUEVA],
    ] as const;
    for (const [codigo, mensaje] of casos422) {
      it(`un 422 «${codigo}» se muestra en la pantalla, sin detalles internos, y se vacían los campos`, async () => {
        const { f, el, ctl } = await conCambio();
        enviar(el, 'provisional', 'abcd');
        f.detectChanges(); // lo escrito llega al campo antes de la respuesta, como en uso real
        ctl
          .expectOne(`${API}/core/sesiones/contrasena`)
          .flush(
            { codigo, mensaje: 'Detalle interno: core_usuario' },
            { status: 422, statusText: 'x' },
          );
        await tick();
        f.detectChanges();
        expect(aviso(el)).toContain(mensaje);
        expect(aviso(el)).not.toContain('core_usuario');
        expect(el.querySelector('app-cambio-contrasena')).not.toBeNull();
        el.querySelectorAll<HTMLInputElement>('app-cambio-contrasena input').forEach((i) =>
          expect(i.value).toBe(''),
        );
      });
    }

    it('un error del servidor muestra el mensaje general', async () => {
      const { f, el, ctl } = await conCambio();
      enviar(el, 'provisional', 'abcd');
      ctl
        .expectOne(`${API}/core/sesiones/contrasena`)
        .flush(null, { status: 500, statusText: 'x' });
      await tick();
      f.detectChanges();
      expect(aviso(el)).toContain(MENSAJE_SERVIDOR);
    });

    const reglas = [
      ['largo', /largo permitido \(de 4 a 8 caracteres\)/],
      ['contiene-usuario', /contiene el nombre de acceso/],
      ['comun', /demasiado común/],
      ['repetida', /igual a la actual o a la anterior/],
    ] as const;
    for (const [regla, texto] of reglas) {
      it(`IT-015 / IT-019: un 422 de política con la regla «${regla}» la explica en la pantalla`, async () => {
        const { f, el, ctl } = await conCambio();
        enviar(el, 'provisional', 'abcd');
        ctl.expectOne(`${API}/core/sesiones/contrasena`).flush(
          {
            codigo: 'core.usuario.contrasena_no_cumple_politica',
            mensaje: 'Detalle interno: core_usuario',
            detalle: [{ campo: 'contrasenaNueva', mensaje: regla }],
          },
          { status: 422, statusText: 'x' },
        );
        await tick();
        f.detectChanges();
        expect(aviso(el)).toMatch(texto);
        expect(aviso(el)).not.toContain('core_usuario');
        expect(el.querySelector('app-cambio-contrasena')).not.toBeNull();
      });
    }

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

    it('M27: con la confirmación de cierre abierta, la pantalla de cambio queda inert y vuelve al cancelar', async () => {
      const { f, el } = await conCambio();
      const baja = TestBed.inject(CapturaServicio).registrar(() => true);
      const sesion = TestBed.inject(SesionServicio);
      sesion.solicitarCierre();
      f.detectChanges();
      expect(sesion.cierrePendiente()).toBe(true);
      expect(el.querySelector('app-cambio-contrasena')?.hasAttribute('inert')).toBe(true);
      sesion.cancelarCierre();
      f.detectChanges();
      expect(el.querySelector('app-cambio-contrasena')?.hasAttribute('inert')).toBe(false);
      baja();
    });

    it('axe: la pantalla de cambio, sin violaciones', async () => {
      const { el } = await conCambio();
      expect(await violacionesAxe(el.querySelector('app-cambio-contrasena')!)).toEqual([]);
    });
  });

  it('hay una sola región de notificaciones (IT-010: el cascarón la pone una vez)', async () => {
    const { el } = await montar();
    expect(el.querySelectorAll('ui-notificaciones')).toHaveLength(1);
    expect(el.querySelectorAll('ui-notificaciones [aria-live="polite"]')).toHaveLength(1);
  });
});

describe('Indicador de respaldo en la barra superior (IT-020, alcance 9; criterio 8)', () => {
  afterEach(limpiar);
  const RESPALDO = `${API}/core/respaldos/estado`;
  const PERMISO = [{ permiso: 'core.respaldo.consultar', limite: null }];

  it('con core002 apagada la barra no cambia: ni indicador ni consulta', async () => {
    const { f, el, ctl } = await montar(PERMISO);
    f.detectChanges();
    await tick();
    expect(el.querySelector('app-indicador-respaldo')).toBeNull();
    ctl.expectNone(RESPALDO);
  });

  it('con core002 y el permiso, el semáforo está en la barra superior', async () => {
    const { f, el, ctl } = await montar(PERMISO, { banderas: { core002: true } });
    f.detectChanges();
    await tick();
    ctl.expectOne(RESPALDO).flush({ resultado: 'correcto', semaforo: 'verde' });
    await tick();
    f.detectChanges();
    expect(el.querySelector('header [data-respaldo]')?.textContent).toContain('Respaldo al día');
  });
});

describe('Rótulos del riel (IT-052, menús por rol)', () => {
  it('IT-052: «Existencias» en negrita se parte con guion blando y el enlace conserva su nombre', () => {
    const s = SECCIONES.find((x) => x.id === 'existencias');
    expect(s?.rotulo).toContain('\u00AD');
    expect(s?.rotulo.replace(/\u00AD/g, '')).toBe('Existencias');
    expect(s?.titulo).toBe('Existencias');
  });
});

describe('Campana de avisos en la barra superior (IT-428, SPEC-CORE-003 §6.2)', () => {
  afterEach(limpiar);
  const RESUMEN = `${API}/core/avisos/resumen`;

  it('con core002 apagada la barra no cambia: ni campana ni consulta', async () => {
    const { f, el, ctl } = await montar();
    f.detectChanges();
    await tick();
    expect(el.querySelector('app-campana-de-avisos')).toBeNull();
    ctl.expectNone(RESUMEN);
  });

  it('con core002 la campana está en la barra y muestra el contador del servidor', async () => {
    const { f, el, ctl } = await montar(undefined, { banderas: { core002: true } });
    f.detectChanges();
    await tick();
    ctl.expectOne(RESUMEN).flush({ noLeidos: 4, criticosNoLeidos: 0 });
    await tick();
    f.detectChanges();
    expect(el.querySelector('header [data-contador]')?.textContent).toBe('4');
    expect(el.querySelector('header [data-campana]')?.getAttribute('aria-label')).toBe(
      'Avisos, 4 sin leer',
    );
  });
});

describe('Cascaron: franja de licencia (IT-630)', () => {
  afterEach(limpiar);

  it('con core002 y core.parametro.editar, la franja está en el área de trabajo', async () => {
    const { f, el, ctl } = await montar([{ permiso: 'core.parametro.editar', limite: null }], {
      banderas: { core002: true },
    });
    ctl.expectOne(`${API}/core/licencia`).flush({ avisos: [{ mensaje: 'Aviso ficticio' }] });
    await tick();
    f.detectChanges();
    expect(el.querySelector('main [data-franja-licencia]')?.textContent).toContain(
      'Aviso ficticio',
    );
  });
});

describe('Encabezado con hasta cinco estatus; el sexto va en «Más» (DEC-320 g, IT-888)', () => {
  afterEach(limpiar);
  const RESPALDO = `${API}/core/respaldos/estado`;
  const INSTALACION = `${API}/core/instalacion`;
  const PERMISOS = [
    { permiso: 'core.respaldo.consultar', limite: null },
    { permiso: 'core.sucursal.administrar', limite: null },
  ];
  const respaldo = (conCertificado: boolean) => ({
    ultimoRespaldoEn: '2026-12-01T03:00:00-06:00',
    resultado: 'correcto',
    semaforo: 'verde',
    tareasFallidas: [{ tarea: 'prueba.una', falloEn: '2026-12-01T03:00:00Z', detalle: null }],
    ...(conCertificado
      ? {
          certificado: {
            venceEn: '2027-03-15T18:30:00+00:00',
            diasRestantes: 30,
            semaforo: 'amarillo',
          },
        }
      : {}),
  });

  async function conEstatus(conCertificado: boolean) {
    const m = await montar(PERMISOS, { banderas: { core002: true } });
    m.f.detectChanges();
    await tick();
    m.ctl.expectOne(INSTALACION).flush({ tipo: 'demo', catalogos: 'pendientes' });
    m.ctl.expectOne(RESPALDO).flush(respaldo(conCertificado));
    await tick();
    m.f.detectChanges();
    await tick();
    m.f.detectChanges();
    return m;
  }

  it('con seis estatus, cinco quedan en la barra y el certificado pasa a «Más»', async () => {
    const { el } = await conEstatus(true);
    const barra = el.querySelector('header') as HTMLElement;
    expect(barra.querySelector('[data-conexion]')).not.toBeNull();
    expect(barra.querySelector('[data-aviso-demo]')).not.toBeNull();
    expect(barra.querySelector('[data-aviso-sat]')).not.toBeNull();
    expect(barra.querySelector('[data-respaldo]')).not.toBeNull();
    expect(barra.querySelector('details[data-tareas]')).not.toBeNull();
    expect(barra.querySelector('details[data-certificado]')).toBeNull();
    const mas = barra.querySelector('details[data-mas-estatus]') as HTMLDetailsElement;
    expect(mas.querySelector('summary')?.textContent).toContain('Más (1)');
    const fila = mas.querySelector('li[data-estatus="certificado"]');
    expect(fila?.textContent).toContain('Certificado por vencer');
    expect(fila?.textContent).toContain('15/03/27');
    mas.open = true;
    // Solo la barra: el riel tiene su propia prueba de accesibilidad.
    expect(await violacionesAxe(barra)).toEqual([]);
  });

  it('con cinco estatus no hay «Más» y todos están en la barra', async () => {
    const { el } = await conEstatus(false);
    expect(el.querySelector('header details[data-mas-estatus]')).toBeNull();
    expect(el.querySelector('header details[data-tareas]')).not.toBeNull();
    expect(el.querySelector('header [data-aviso-sat]')).not.toBeNull();
  });
});
