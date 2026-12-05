import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { NotificacionServicio } from '@ui';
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
import { CADA_CUANTO_SE_PREGUNTA } from './exportaciones-panel';
import { rutasReportes } from './rutas';

const PERIODO = 'desde=2026-12-01&hasta=2026-12-07';

async function montar(url: string, concedidos: string[]) {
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
      q[0].flush(LISTA(DEF_VENTAS, DEF_MARGENES, DEF_EXISTENCIAS));
      break;
    }
  }
  await nav;
  await asentar(h.fixture);
  return { ctl, el: h.fixture.nativeElement as HTMLElement, f: h.fixture };
}

const exportar = (ctl: HttpTestingController) => {
  const q = ctl.match((r) => r.url === `${REP}/ventas` && r.params.has('formato'));
  expect(q.length).toBe(1);
  return q[0];
};
/** Anota el nombre de cada archivo que la pantalla entrega al navegador. */
function espiarDescarga(): string[] {
  const nombres: string[] = [];
  Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:prueba'), revokeObjectURL: vi.fn() });
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
    this: HTMLAnchorElement,
  ) {
    nombres.push(this.download);
  });
  return nombres;
}
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const EXPORTACION = (estado: string, extra: object = {}) => ({
  id: 'e-1',
  reporte: 'ventas',
  titulo: 'Ventas por periodo',
  filtros: {},
  formato: 'xlsx',
  estado,
  solicitadoEn: '2026-12-03T10:00:00-06:00',
  ...extra,
});

describe('Exportación de reportes (IT-057, SPEC-REP-001 §6.1 punto 4)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
  });

  async function conVentas() {
    const m = await montar(`/reportes/ventas?${PERIODO}`, ['rep.ventas.consultar']);
    m.ctl.match((r) => r.url === `${REP}/ventas`).forEach((q) => q.flush(VENTAS_POR_DIA));
    await asentar(m.f);
    return m;
  }

  it('H-2 (SPEC-REP-001 §6.1 punto 4): el archivo lleva el orden de la pantalla, sin página ni tamaño', async () => {
    const bajadas = espiarDescarga();
    const m = await montar(`/reportes/ventas?${PERIODO}&orden=-ventaNeta`, [
      'rep.ventas.consultar',
    ]);
    m.ctl.match((r) => r.url === `${REP}/ventas`).forEach((q) => q.flush(VENTAS_POR_DIA));
    await asentar(m.f);
    (m.el.querySelector('[data-exportar="xlsx"]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = exportar(m.ctl);
    expect(q.request.params.get('orden')).toBe('-ventaNeta');
    expect(q.request.params.has('pagina')).toBe(false);
    expect(q.request.params.has('tamano')).toBe(false);
    q.flush(new Blob(['x']), {
      headers: { 'Content-Disposition': 'attachment; filename="ventas_S1.xlsx"' },
    });
    await asentar(m.f);
    expect(bajadas).toEqual(['ventas_S1.xlsx']);
  });

  it('camino inmediato: 200 baja el archivo con el nombre del servidor, sin página ni tamaño', async () => {
    const bajadas = espiarDescarga();
    const { ctl, el, f } = await conVentas();
    (el.querySelector('[data-exportar="xlsx"]') as HTMLButtonElement).click();
    await asentar(f);
    const q = exportar(ctl);
    expect(q.request.params.get('formato')).toBe('xlsx');
    expect(q.request.params.get('desde')).toBe('2026-12-01');
    expect(q.request.params.has('pagina')).toBe(false);
    q.flush(new Blob(['x']), {
      headers: { 'Content-Disposition': 'attachment; filename="ventas_S1.xlsx"' },
    });
    await asentar(f);
    expect(bajadas).toEqual(['ventas_S1.xlsx']);
  });

  it('segundo plano: 202 avisa «Se está preparando» y abre «Mis exportaciones»', async () => {
    const { ctl, el, f } = await conVentas();
    (el.querySelector('[data-exportar="pdf"]') as HTMLButtonElement).click();
    await asentar(f);
    exportar(ctl).flush(new Blob([JSON.stringify({ exportacionId: 'e-1', estado: 'pendiente' })]), {
      status: 202,
      statusText: 'Accepted',
    });
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${REP}/exportaciones`)
      .flush({ datos: [EXPORTACION('pendiente')] });
    await asentar(f);
    expect(TestBed.inject(NotificacionServicio).actual()?.texto).toContain('Se está preparando');
    expect(panel().textContent).toContain('En espera');
  });

  it('error: demasiadas filas se dice con su regla y no baja nada', async () => {
    const bajadas = espiarDescarga();
    const { ctl, el, f } = await conVentas();
    (el.querySelector('[data-exportar="xlsx"]') as HTMLButtonElement).click();
    await asentar(f);
    exportar(ctl).flush(
      new Blob([
        JSON.stringify({ codigo: 'rep.exportacion.demasiadas_filas', filas: 9, maximo: 5 }),
      ]),
      {
        status: 422,
        statusText: 'x',
      },
    );
    await asentar(f);
    expect(el.querySelector('[data-error]')!.textContent).toContain('demasiadas filas');
    expect(bajadas).toEqual([]);
  });

  it('el panel pregunta cada 5 segundos mientras haya una en curso y avisa al terminar (aria-live)', async () => {
    const { ctl, el, f } = await conVentas();
    const pendientes: (() => void)[] = [];
    const real = globalThis.setTimeout;
    vi.spyOn(globalThis, 'setTimeout').mockImplementation(((fn: () => void, ms?: number) => {
      if (ms === CADA_CUANTO_SE_PREGUNTA) {
        pendientes.push(fn);
        return 0 as unknown as ReturnType<typeof setTimeout>;
      }
      return real(fn, ms);
    }) as typeof setTimeout);
    (el.querySelector('[data-mis-exportaciones]') as HTMLButtonElement).click();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${REP}/exportaciones`)
      .flush({ datos: [EXPORTACION('procesando')] });
    await asentar(f);
    expect(pendientes.length).toBe(1);
    pendientes[0]();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${REP}/exportaciones`)
      .flush({ datos: [EXPORTACION('lista', { filas: 2, venceEn: '2026-12-06T10:00:00-06:00' })] });
    await asentar(f);
    expect(panel().querySelector('[data-anuncio]')!.textContent).toContain(
      'está lista para descargar',
    );
    expect(panel().querySelector('[data-anuncio]')!.getAttribute('aria-live')).toBe('polite');
    expect(pendientes.length).toBe(1); // ya no hay en curso: deja de preguntar
    expect(await violacionesAxe(panel())).toEqual([]);
  });

  it('descargar una lista, y una caducada o fallida lo dice sin ofrecer archivo', async () => {
    const bajadas = espiarDescarga();
    const { ctl, el, f } = await conVentas();
    (el.querySelector('[data-mis-exportaciones]') as HTMLButtonElement).click();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${REP}/exportaciones`)
      .flush({
        datos: [
          EXPORTACION('lista'),
          { ...EXPORTACION('caducada'), id: 'e-2' },
          {
            ...EXPORTACION('fallida', {
              error: { codigo: 'x', mensaje: 'No se pudo armar el archivo.' },
            }),
            id: 'e-3',
          },
        ],
      });
    await asentar(f);
    expect(panel().querySelectorAll('[data-descargar]').length).toBe(1);
    expect(panel().textContent).toContain('El archivo caducó');
    expect(panel().textContent).toContain('No se pudo armar el archivo.');
    (panel().querySelector('[data-descargar]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectOne(`${REP}/exportaciones/e-1/archivo`).flush(new Blob(['x']), {
      headers: { 'Content-Disposition': 'attachment; filename="a.xlsx"' },
    });
    await asentar(f);
    expect(bajadas).toEqual(['a.xlsx']);
  });

  it('una que caducó mientras tanto: el 410 se dice y se vuelve a leer la lista', async () => {
    espiarDescarga();
    const { ctl, el, f } = await conVentas();
    (el.querySelector('[data-mis-exportaciones]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectOne((r) => r.url === `${REP}/exportaciones`).flush({ datos: [EXPORTACION('lista')] });
    await asentar(f);
    (panel().querySelector('[data-descargar]') as HTMLButtonElement).click();
    await asentar(f);
    ctl
      .expectOne(`${REP}/exportaciones/e-1/archivo`)
      .flush(new Blob([JSON.stringify({ codigo: 'rep.exportacion.caducada' })]), {
        status: 410,
        statusText: 'Gone',
      });
    await asentar(f);
    expect(panel().querySelector('[data-error]')!.textContent).toContain('El archivo caducó');
    ctl
      .expectOne((r) => r.url === `${REP}/exportaciones`)
      .flush({ datos: [EXPORTACION('caducada')] });
  });
});
