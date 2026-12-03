import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  DEF_EXISTENCIAS,
  DEF_MARGENES,
  DEF_VENTAS,
  LISTA,
  REP,
  VENTAS_POR_DIA,
} from './datos-de-prueba';
import { rutasReportes } from './rutas';

async function montar(url: string, concedidos: string[], lista: object) {
  const ctl = configurar(rutasReportes, { banderas: { rep: true } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const nav = h.navigateByUrl(url);
  for (let i = 0; i < 400; i++) {
    await new Promise((r) => setTimeout(r));
    const q = ctl.match(REP);
    if (q.length) {
      q[0].flush(lista);
      break;
    }
  }
  await nav;
  await asentar(h.fixture);
  return { ctl, el: h.fixture.nativeElement as HTMLElement, f: h.fixture };
}

const CON_FOLIO = {
  ...VENTAS_POR_DIA,
  columnas: [
    { clave: 'folio', titulo: 'Folio', tipo: 'codigo' },
    { clave: 'ventaNeta', titulo: 'Venta neta', tipo: 'importe' },
  ],
  datos: [
    { folio: 'V-0001', ventaNeta: 116, documentoId: 'd-1' },
    { folio: 'V-0002', ventaNeta: 58, documentoId: 'd-2' },
  ],
  totales: { ventaNeta: 174 },
};

describe('Lista de reportes (IT-057)', () => {
  afterEach(limpiar);

  it('tarjetas por grupo, en el orden del contrato, con buscador; márgenes no aparece sin su permiso', async () => {
    const { el, f } = await montar(
      '/reportes',
      ['rep.ventas.consultar', 'rep.inventario.consultar'],
      LISTA(DEF_EXISTENCIAS, DEF_MARGENES, DEF_VENTAS),
    );
    expect([...el.querySelectorAll('h3')].map((h) => h.textContent)).toEqual([
      'Ventas',
      'Inventario',
    ]);
    expect(el.textContent).not.toContain('Márgenes');
    expect(el.querySelectorAll('[data-reporte]').length).toBe(2);
    expect(el.querySelector('[data-reporte]')!.getAttribute('href')).toBe('/reportes/ventas');
    expect(await violacionesAxe(el)).toEqual([]);
    const buscar = el.querySelector('input') as HTMLInputElement;
    buscar.value = 'existen';
    buscar.dispatchEvent(new Event('input', { bubbles: true }));
    await asentar(f);
    expect(el.querySelectorAll('[data-reporte]').length).toBe(1);
  });

  it('con permiso de margen aparece su grupo', async () => {
    const { el } = await montar('/reportes', ['rep.margen.consultar'], LISTA(DEF_MARGENES));
    expect(el.querySelector('h3')!.textContent).toBe('Márgenes');
  });

  it('sin reportes: el texto exacto del contrato', async () => {
    const { el } = await montar('/reportes', ['rep.ventas.consultar'], LISTA());
    expect(el.querySelector('[data-sin-reportes]')!.textContent).toContain(
      'No tiene reportes asignados. Pídalos a quien administra los usuarios.',
    );
  });
});

describe('Enlace al documento de origen (IT-057)', () => {
  afterEach(limpiar);

  it('con permiso de documentos, el folio abre el documento', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/ventas?desde=2026-12-01&hasta=2026-12-07',
      ['rep.ventas.consultar'],
      LISTA(DEF_VENTAS),
    );
    const q = ctl.match((r) => r.url === `${REP}/ventas`);
    expect(q.length).toBe(1);
    q[0].flush(CON_FOLIO);
    await asentar(f);
    const enlace = el.querySelector('.enlace') as HTMLButtonElement;
    expect(enlace.getAttribute('aria-label')).toBe('Abrir el documento V-0001');
    enlace.click();
    // El diálogo se carga con una importación diferida: se espera su petición (y se contesta) antes de terminar la prueba,
    // para que no llegue después de destruir el módulo de pruebas (NG0205).
    const abierto = async () => {
      for (let i = 0; i < 3000; i++) {
        await new Promise((r) => setTimeout(r, 5));
        const q = ctl.match((r) => r.url === `${API}/ven/documentos/d-1`);
        if (q.length > 0) return q;
      }
      return [];
    };
    const pedidos = await abierto();
    expect(pedidos.length).toBeGreaterThan(0);
    pedidos.forEach((q) => q.flush(null, { status: 404, statusText: 'No encontrado' }));
    await asentar(f);
    expect(document.querySelector('.ui-panel-lateral')).not.toBeNull();
  });

  it('sin permiso para ver documentos, el folio es solo texto', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/ventas?desde=2026-12-01&hasta=2026-12-07',
      ['rep.ventas.consultar_propias'],
      LISTA(DEF_VENTAS),
    );
    const q = ctl.match((r) => r.url === `${REP}/ventas`);
    expect(q.length).toBe(1);
    q[0].flush(CON_FOLIO);
    await asentar(f);
    expect(el.querySelector('.enlace')).toBeNull();
    expect(el.textContent).toContain('V-0001');
  });
});
