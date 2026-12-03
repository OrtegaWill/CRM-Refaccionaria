import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { NotificacionServicio } from '@ui';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  DEF_EXISTENCIAS,
  DEF_VENTAS,
  LISTA,
  REP,
  REP_REAL,
  VENTAS_POR_DIA,
} from './datos-de-prueba';
import { rutasReportes } from './rutas';

const PERIODO = 'desde=2026-12-01&hasta=2026-12-07';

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
  return { h, ctl, el: h.fixture.nativeElement as HTMLElement, f: h.fixture };
}

const etiquetas = (el: HTMLElement, sel: string) =>
  [...el.querySelectorAll(sel)].map((x) => (x.textContent ?? '').trim());

describe('Qué filtro es un selector lo dice conOpciones (IT-057, SPEC-REP-001 §6.1)', () => {
  afterEach(limpiar);

  it('márgenes: vendedor, marca y categoría son selectores; no hay campo de texto para ellos', async () => {
    const { ctl, el } = await montar(
      `/reportes/margenes?${PERIODO}`,
      ['rep.margen.consultar'],
      REP_REAL,
    );
    const sels = [...el.querySelectorAll('app-selector-de-filtro')].map(
      (x) => x.getAttribute('ng-reflect-filtro') ?? x.textContent,
    );
    expect(sels.length).toBe(3);
    const campos = etiquetas(el, 'ui-campo label');
    expect(campos.some((t) => /Vendedor|Marca|Categoría/.test(t))).toBe(false);
    ctl.match(() => true);
  });

  it('bajo margen: vendedor y autorizador son selectores', async () => {
    const { ctl, el } = await montar(
      `/reportes/ventas-bajo-margen?${PERIODO}`,
      ['rep.margen.consultar'],
      REP_REAL,
    );
    expect(el.querySelectorAll('app-selector-de-filtro').length).toBe(2);
    expect(
      ctl.match((r) => r.url === `${REP}/ventas-bajo-margen/opciones/autorizadorId`).length,
    ).toBe(1);
  });

  it('excepciones: solicitante, autorizador y acción son selectores; estado sigue siendo lista fija', async () => {
    const { ctl, el } = await montar(
      `/reportes/excepciones?${PERIODO}`,
      ['core.bitacora.consultar'],
      REP_REAL,
    );
    expect(el.querySelectorAll('app-selector-de-filtro').length).toBe(3);
    expect(ctl.match((r) => r.url === `${REP}/excepciones/opciones/solicitanteId`).length).toBe(1);
    expect(el.textContent).toContain('Estado');
  });

  it('un filtro de tipo id sin conOpciones se omite: nadie escribe un identificador, y no se manda', async () => {
    const def = {
      ...DEF_VENTAS,
      filtros: [
        ...DEF_VENTAS.filtros.filter((f) => f.clave !== 'vendedorId'),
        { clave: 'otroId', titulo: 'Persona rara', tipo: 'id', obligatorio: false },
      ],
    };
    const { ctl, el } = await montar(
      `/reportes/ventas?${PERIODO}&otroId=x`,
      ['rep.ventas.consultar'],
      LISTA(def),
    );
    expect(el.textContent).not.toContain('Persona rara');
    expect(el.querySelector('app-selector-de-filtro')).toBeNull();
    const q = ctl.match((r) => r.url === `${REP}/ventas`);
    expect(q.length).toBe(1);
    expect(q[0].request.params.has('otroId')).toBe(false);
  });
});

describe('Exportar y cambiar de reporte (IT-057)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
  });

  function espiar(): string[] {
    const n: string[] = [];
    Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:prueba'), revokeObjectURL: vi.fn() });
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      n.push(this.download);
    });
    return n;
  }

  async function pendiente(formato: 'xlsx' | 'pdf') {
    const m = await montar(
      `/reportes/ventas?${PERIODO}`,
      ['rep.ventas.consultar', 'rep.inventario.consultar'],
      LISTA(DEF_VENTAS, DEF_EXISTENCIAS),
    );
    m.ctl.match((r) => r.url === `${REP}/ventas`).forEach((q) => q.flush(VENTAS_POR_DIA));
    await asentar(m.f);
    (m.el.querySelector(`[data-exportar="${formato}"]`) as HTMLButtonElement).click();
    await asentar(m.f);
    const exp = m.ctl.match((r) => r.url === `${REP}/ventas` && r.params.has('formato'));
    expect(exp.length).toBe(1);
    await m.h.navigateByUrl('/reportes/existencias');
    await asentar(m.f);
    m.ctl.match((r) => r.url === REP).forEach((q) => q.flush(LISTA(DEF_VENTAS, DEF_EXISTENCIAS)));
    await asentar(m.f);
    return { ...m, exp: exp[0] };
  }

  it('la descarga inmediata que llega tarde se entrega con el nombre de su reporte, no como del actual', async () => {
    const bajadas = espiar();
    const { exp, f } = await pendiente('xlsx');
    exp.flush(new Blob(['x']), {
      headers: { 'Content-Disposition': 'attachment; filename="ventas_S1.xlsx"' },
    });
    await asentar(f);
    expect(bajadas).toEqual(['ventas_S1.xlsx']);
    const t = TestBed.inject(NotificacionServicio).actual()?.texto ?? '';
    expect(t).toContain('ventas_S1.xlsx');
    expect(t).toContain('«Ventas por periodo»');
  });

  it('el 202 que llega tarde avisa por su reporte y no abre «Mis exportaciones»', async () => {
    const { exp, f } = await pendiente('pdf');
    exp.flush(new Blob([JSON.stringify({ exportacionId: 'e-1', estado: 'pendiente' })]), {
      status: 202,
      statusText: 'Accepted',
    });
    await asentar(f);
    expect(TestBed.inject(NotificacionServicio).actual()?.texto).toContain('«Ventas por periodo»');
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });
});

describe('Tabla: filas del resultado completo (IT-057)', () => {
  afterEach(limpiar);

  it('aria-rowcount trae el total de registros (más el encabezado) y aria-rowindex sigue la página', async () => {
    const { ctl, el, f } = await montar(
      `/reportes/ventas?${PERIODO}`,
      ['rep.ventas.consultar'],
      LISTA(DEF_VENTAS),
    );
    ctl
      .match((r) => r.url === `${REP}/ventas`)
      .forEach((q) => q.flush({ ...VENTAS_POR_DIA, total: 120, pagina: 3, tamano: 50 }));
    await asentar(f);
    const t = el.querySelector('table')!;
    expect(t.getAttribute('aria-rowcount')).toBe('121');
    expect(t.querySelector('thead tr')!.getAttribute('aria-rowindex')).toBe('1');
    expect(t.querySelector('tbody tr')!.getAttribute('aria-rowindex')).toBe('102');
  });
});
