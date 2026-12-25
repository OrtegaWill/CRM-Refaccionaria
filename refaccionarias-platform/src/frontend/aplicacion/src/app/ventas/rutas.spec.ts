import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';
import { buscadorDeCatalogo, buscadorDeExtension } from './buscadores';

async function ir(url: string, concedidos: string[], venPos: boolean, fis = false) {
  const ctl = configurar(routes, { banderas: { venPos, fis } as never });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
  }
  ctl.match(() => true);
  return {
    url: () => TestBed.inject(Router).url,
    el: h.fixture.nativeElement as HTMLElement,
    f: h.fixture,
  };
}

describe('Rutas de VEN y POS detrás de la bandera venPos (IT-033)', () => {
  afterEach(limpiar);

  it('con la bandera apagada, /venta, /ventas y /caja siguen siendo la pantalla pendiente de siempre', async () => {
    for (const ruta of ['/venta', '/ventas', '/caja']) {
      TestBed.resetTestingModule();
      const r = await ir(
        ruta,
        ['ven.venta.crear', 'pos.cobro.registrar', 'pos.turno.abrir'],
        false,
      );
      expect(r.url()).toBe(ruta);
      expect(r.el.querySelector('app-pantalla-pendiente')).not.toBeNull();
    }
  });

  it('con la bandera apagada, una subruta como /caja/turno no coincide con ninguna ruta', async () => {
    await expect(ir('/caja/turno', ['pos.turno.abrir'], false)).rejects.toThrow(
      /Cannot match any routes/,
    );
  });

  it('encendida, /caja va a la primera subsección con permiso y cada una solo se ofrece con el suyo', async () => {
    const r = await ir('/caja', ['pos.cobro.registrar'], true);
    expect(r.url()).toBe('/caja/pendientes');
    expect(r.el.textContent).toContain('Pendientes de cobro');
    expect(r.el.textContent).not.toContain('Mi turno');
    expect(r.el.textContent).not.toContain('Cajas');
    TestBed.resetTestingModule();
    const t = await ir('/caja', ['pos.turno.abrir', 'core.sucursal.administrar'], true);
    expect(t.el.textContent).toContain('Mi turno');
    expect(t.el.textContent).toContain('Cajas');
  });

  it('las reglas de descuento solo con cat.precio.administrar', async () => {
    // Diseño 2026-12: las pestañas que no son principales van en «Más opciones»; se abre para ver todas.
    const abrirMas = async (r: Awaited<ReturnType<typeof ir>>) => {
      r.el.querySelector<HTMLButtonElement>('[data-mas-opciones]')?.click();
      await asentar(r.f);
    };
    const sin = await ir('/ventas', ['ven.venta.crear'], true);
    await abrirMas(sin);
    expect(sin.el.textContent).not.toContain('Reglas de descuento');
    TestBed.resetTestingModule();
    const con = await ir('/ventas', ['ven.venta.crear', 'cat.precio.administrar'], true);
    await abrirMas(con);
    expect(con.el.querySelector('[data-menu-mas]')?.textContent).toContain('Reglas de descuento');
  });

  it('por la dirección, /ventas/reglas sin permiso no se abre', async () => {
    const r = await ir('/ventas/reglas', ['ven.venta.crear'], true);
    expect(r.url()).not.toBe('/ventas/reglas');
  });

  // IT-878 (DEC-317): las guardias de cada ruta se vigilan por la dirección, con el destino de hoy.
  describe('Guardias por la dirección (IT-878)', () => {
    it('/caja/cajas sin core.sucursal.administrar vuelve a la primera subsección de Caja', async () => {
      const r = await ir('/caja/cajas', ['pos.turno.abrir'], true);
      expect(r.url()).toBe('/caja/turno');
      expect(r.el.querySelector('app-cajas')).toBeNull();
    });

    it('/caja/cajas con core.sucursal.administrar se abre', async () => {
      const r = await ir('/caja/cajas', ['pos.turno.abrir', 'core.sucursal.administrar'], true);
      expect(r.url()).toBe('/caja/cajas');
    });

    it('/ventas/facturas con fis y fis.comprobante.consultar se abre', async () => {
      const r = await ir(
        '/ventas/facturas',
        ['fis.comprobante.consultar', 'ven.venta.crear'],
        true,
        true,
      );
      expect(r.url()).toBe('/ventas/facturas');
    });

    it('/ventas/facturas con la bandera fis apagada va a Documentos', async () => {
      const r = await ir(
        '/ventas/facturas',
        ['fis.comprobante.consultar', 'ven.venta.crear'],
        true,
        false,
      );
      expect(r.url()).toBe('/ventas/documentos');
    });

    it('/ventas/facturas sin fis.comprobante.consultar va a Documentos', async () => {
      const r = await ir('/ventas/facturas', ['ven.venta.crear'], true, true);
      expect(r.url()).toBe('/ventas/documentos');
    });

    it('/caja sin ningún permiso de Caja no abre la sección', async () => {
      const r = await ir('/caja', ['ven.venta.crear'], true);
      expect(r.url().startsWith('/caja')).toBe(false);
      expect(r.el.textContent).not.toContain('Mi turno');
    });

    it('/ventas sin ningún permiso de Ventas no abre la sección', async () => {
      const r = await ir('/ventas', ['pos.turno.abrir'], true);
      expect(r.url().startsWith('/ventas')).toBe(false);
    });
  });

  describe('Factura consolidada (IT-621; SPEC-VEN-004 §5, D3)', () => {
    const TODOS = ['fis.factura.emitir', 'fis.comprobante.consultar', 'rep.ventas.consultar'];

    it('con fis y los tres permisos se ofrece y se abre', async () => {
      const r = await ir('/ventas/factura-consolidada', TODOS, true, true);
      expect(r.url()).toBe('/ventas/factura-consolidada');
      expect(r.el.textContent).toContain('Factura consolidada');
      expect(r.el.querySelector('app-factura-consolidada')).not.toBeNull();
    });

    it('con la bandera fis apagada no se ofrece ni se abre por la dirección', async () => {
      // Con ven.venta.crear la sección Ventas sí se abre: solo la bandera impide la pantalla.
      const r = await ir('/ventas/factura-consolidada', [...TODOS, 'ven.venta.crear'], true, false);
      expect(r.url()).toBe('/ventas/documentos');
      expect(r.url()).not.toBe('/ventas/factura-consolidada');
      expect(r.el.querySelector('app-factura-consolidada')).toBeNull();
      expect(r.el.textContent).not.toContain('Factura consolidada');
    });

    for (const falta of TODOS) {
      it(`sin ${falta} no se ofrece ni se abre por la dirección`, async () => {
        const r = await ir(
          '/ventas/factura-consolidada',
          [...TODOS.filter((p) => p !== falta), 'ven.venta.crear'],
          true,
          true,
        );
        expect(r.url()).not.toBe('/ventas/factura-consolidada');
        expect(r.el.querySelector('app-factura-consolidada')).toBeNull();
        expect(r.el.textContent).not.toContain('Factura consolidada');
      });
    }
  });

  it('encendida, /venta abre la venta de mostrador con ven.venta.crear', async () => {
    const r = await ir('/venta', ['ven.venta.crear'], true);
    expect(r.url()).toBe('/venta');
    expect(r.el.querySelector('app-venta-mostrador')).not.toBeNull();
  });
});

describe('Buscadores del mostrador: la extensión es un punto de conexión (IT-033; DEC-125)', () => {
  it('el catálogo comercial busca activos y devuelve solo conceptoId, código y nombre', async () => {
    let pedido: object | null = null;
    const b = buscadorDeCatalogo({
      listarConceptos: async (c: object) => {
        pedido = c;
        return {
          ok: true,
          valor: { datos: [{ id: 'c-1', codigo: 'X1', nombre: 'Uno', otro: 1 }], total: 1 },
        };
      },
    } as never);
    const r = await b.buscar('x1');
    expect(pedido).toEqual({ pagina: 1, tamano: 8, q: 'x1', estado: 'activo' });
    expect(r).toEqual({
      ok: true,
      valor: { total: 1, datos: [{ conceptoId: 'c-1', codigo: 'X1', nombre: 'Uno' }] },
    });
  });

  it('la extensión se adapta al mismo contrato y conserva existencia y precio informativos', async () => {
    const b = buscadorDeExtension({
      buscar: async () => ({
        ok: true,
        valor: {
          total: 1,
          datos: [
            {
              conceptoId: 'c-2',
              codigo: 'X2',
              nombre: 'Dos',
              existencia: 4,
              precio: 9.5,
              compatibilidad: 'aplica',
            },
          ],
        },
      }),
    } as never);
    const r = await b.buscar('x2');
    expect(r).toEqual({
      ok: true,
      valor: {
        total: 1,
        datos: [{ conceptoId: 'c-2', codigo: 'X2', nombre: 'Dos', existencia: 4, precio: 9.5 }],
      },
    });
  });
});
