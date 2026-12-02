import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

const BANDERAS = { terCat: true, inv: true, aut: true, venPos: true, core002: true };

/** Una sección con subsecciones, el permiso mínimo que abre alguna y la subsección a la que debe volver. */
const SECCIONES = [
  { raiz: '/administracion', permiso: 'core.usuario.administrar', primera: 'usuarios' },
  { raiz: '/clientes', permiso: 'ter.tercero.consultar', primera: 'terceros' },
  { raiz: '/catalogo', permiso: 'cat.producto.consultar', primera: 'conceptos' },
  { raiz: '/existencias', permiso: 'inv.existencia.consultar', primera: 'saldos' },
  { raiz: '/ventas', permiso: 'ven.venta.crear', primera: 'documentos' },
  { raiz: '/caja', permiso: 'pos.cobro.registrar', primera: 'pendientes' },
];

const asentarTodo = async (h: RouterTestingHarness) => {
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r, 5));
  }
};

describe('Pulsar en el menú la sección donde ya se está (IT-035, H3)', () => {
  afterEach(limpiar);

  it.each(SECCIONES)(
    'H3: $raiz vuelve a su primera subsección y no deja la pantalla vacía',
    async ({ raiz, permiso, primera }) => {
      const ctl = configurar(routes, { banderas: BANDERAS });
      const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
      ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(permiso) });
      await Promise.resolve();
      const h = await RouterTestingHarness.create();
      const router = TestBed.inject(Router);
      // Se entra por la raíz: va a la primera subsección.
      await h.navigateByUrl(raiz);
      await asentarTodo(h);
      expect(router.url).toBe(`${raiz}/${primera}`);
      // El menú vuelve a pedir la raíz (routerLink de la sección donde ya se está).
      await router.navigateByUrl(raiz);
      await asentarTodo(h);
      ctl.match(() => true);
      expect(router.url).toBe(`${raiz}/${primera}`);
      const el = h.fixture.nativeElement as HTMLElement;
      expect(el.querySelector('router-outlet')?.nextElementSibling).not.toBeNull();
    },
  );
});
