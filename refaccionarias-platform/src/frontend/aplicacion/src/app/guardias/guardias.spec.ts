import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import {
  API,
  asentar,
  conSesion,
  conSesionConPc,
  configurar,
  configurarConPc,
  identidadDePrueba,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { routes } from '../app.routes';

const permisos = (...p: string[]) => p.map((permiso) => ({ permiso, limite: null }));

async function ir(
  url: string,
  concedidos: string[],
  banderas: { pcConParDeClaves?: boolean; core002?: boolean } = {},
) {
  let ctl;
  if (banderas.pcConParDeClaves) {
    vi.stubGlobal('isSecureContext', true);
    ({ ctl } = await configurarConPc(await identidadDePrueba(), routes));
    await conSesionConPc(ctl, permisos(...concedidos));
  } else {
    ctl = configurar(routes, { banderas });
    await conSesion(ctl, permisos(...concedidos));
  }
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  // Las redirecciones de /administracion a su primera subsección ocurren al pintar la sección.
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
  }
  ctl.match(() => true);
  return { h, ctl, url: () => TestBed.inject(Router).url };
}

describe('Guardias de rutas por permiso (IT-017, alcance 7)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  describe('secciones por prefijo de permiso', () => {
    it('BR-CORE-003: /administracion sin ningún permiso de su módulo va a la primera sección disponible', async () => {
      const r = await ir('/administracion', ['inv.existencia.consultar', 'ven.venta.crear']);
      expect(r.url()).toBe('/venta');
    });

    it('sin permiso de ningún módulo va al inicio, donde el riel dice que no hay secciones', async () => {
      const r = await ir('/caja', []);
      expect(r.url()).toBe('/');
    });

    it('con algún permiso del módulo entra, igual que el riel (seccionVisible)', async () => {
      const r = await ir('/caja', ['pos.caja.abrir']);
      expect(r.url()).toBe('/caja');
    });

    it('el patrón vale para toda sección futura: sin ven. no se abre /ventas ni /venta', async () => {
      for (const ruta of [
        '/venta',
        '/ventas',
        '/taller',
        '/clientes',
        '/catalogo',
        '/existencias',
      ]) {
        TestBed.resetTestingModule();
        const r = await ir(ruta, ['pos.caja.abrir']);
        expect(r.url(), ruta).toBe('/caja');
      }
    });

    it('la dirección no se queda en la ruta rechazada ni entra en bucle cuando solo hay una sección', async () => {
      const r = await ir('/administracion', ['core.usuario.administrar']);
      expect(r.url()).toBe('/administracion/usuarios');
    });
  });

  describe('subsecciones de administración por permiso exacto', () => {
    it('sin core.rol.administrar, /administracion/roles vuelve a /administracion y de ahí a la primera subsección', async () => {
      const r = await ir('/administracion/roles', ['core.usuario.administrar']);
      expect(r.url()).toBe('/administracion/usuarios');
    });

    it('con el permiso de la subsección entra', async () => {
      const r = await ir('/administracion/roles', ['core.rol.administrar']);
      expect(r.url()).toBe('/administracion/roles');
    });

    it('con un permiso de core. pero de ninguna subsección, /administracion muestra el estado vacío', async () => {
      const r = await ir('/administracion/sucursales', ['core.auditoria.consultar']);
      expect(r.url()).toBe('/administracion');
      await asentar(r.h.fixture);
      expect((r.h.routeNativeElement as HTMLElement).textContent).toContain(
        'No tienes subsecciones de administración disponibles',
      );
    });

    it('criterio 9: con la bandera apagada, /administracion/pcs no se abre aunque haya permiso', async () => {
      const r = await ir('/administracion/pcs', [
        'core.usuario.administrar',
        'syn.dispositivo.administrar',
      ]);
      expect(r.url()).toBe('/administracion/usuarios');
    });

    it('con la bandera encendida y el permiso, /administracion/pcs se abre', async () => {
      const r = await ir('/administracion/pcs', ['syn.dispositivo.administrar'], {
        pcConParDeClaves: true,
      });
      expect(r.url()).toBe('/administracion/pcs');
    });

    it('con la bandera encendida, quien solo tiene syn.dispositivo.administrar entra a la sección y a PCs', async () => {
      const r = await ir('/administracion', ['syn.dispositivo.administrar'], {
        pcConParDeClaves: true,
      });
      expect(r.url()).toBe('/administracion/pcs');
    });

    it('con la bandera apagada, ese mismo usuario no entra a Administración', async () => {
      const r = await ir('/administracion', ['syn.dispositivo.administrar']);
      expect(r.url()).toBe('/');
    });
  });

  it('espera a que lleguen los permisos antes de decidir (no rechaza por una lista aún vacía)', async () => {
    const ctl = configurar(routes);
    const sesion = TestBed.inject(SesionServicio);
    const p = sesion.iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    const h = await RouterTestingHarness.create();
    let resuelta = false;
    const nav = h.navigateByUrl('/caja').then(() => (resuelta = true));
    await new Promise((r) => setTimeout(r, 20));
    expect(resuelta).toBe(false);
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos('pos.caja.abrir') });
    await nav;
    expect(TestBed.inject(Router).url).toBe('/caja');
  });

  describe('subsecciones de SPEC-CORE-002 (IT-020, alcance 11)', () => {
    const BITACORA = '/administracion/bitacora';
    const AUTORIZACIONES = '/administracion/autorizaciones';

    it('criterio 8: con la bandera core002 apagada, la dirección escrita a mano no abre la bitácora', async () => {
      const r = await ir(BITACORA, ['core.bitacora.consultar'], {});
      expect(r.url()).not.toBe(BITACORA);
    });

    it('con la bandera encendida y el permiso, la bitácora abre', async () => {
      const r = await ir(BITACORA, ['core.bitacora.consultar'], { core002: true });
      expect(r.url()).toBe(BITACORA);
    });

    it('sin el permiso de la subsección, no abre', async () => {
      const r = await ir('/administracion/series', ['core.bitacora.consultar'], { core002: true });
      expect(r.url()).not.toBe('/administracion/series');
    });

    it('la bandeja de autorizaciones se abre con cualquier permiso «.autorizar»', async () => {
      const r = await ir(AUTORIZACIONES, ['ven.descuento.autorizar'], { core002: true });
      expect(r.url()).toBe(AUTORIZACIONES);
    });

    it('con la bandera apagada, quien solo puede autorizar no entra a Administración', async () => {
      const r = await ir(AUTORIZACIONES, ['ven.descuento.autorizar'], {});
      expect(r.url()).not.toContain('/administracion');
    });

    it('criterio 8: con la bandera apagada la bandeja no abre ni a quien administra y puede autorizar', async () => {
      const r = await ir(
        AUTORIZACIONES,
        ['core.usuario.administrar', 'ven.descuento.autorizar'],
        {},
      );
      expect(r.url()).not.toBe(AUTORIZACIONES);
    });

    it('sin permiso de autorizar, la bandeja no abre', async () => {
      const r = await ir(AUTORIZACIONES, ['core.rol.administrar'], { core002: true });
      expect(r.url()).not.toBe(AUTORIZACIONES);
    });
  });
});
