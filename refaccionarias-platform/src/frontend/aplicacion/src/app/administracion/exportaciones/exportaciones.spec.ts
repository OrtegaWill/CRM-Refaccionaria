import { HttpRequest } from '@angular/common/http';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { elegirOpcion } from '../../../pruebas/inv';
import { routes } from '../../app.routes';
import { Administracion } from '../administracion';
import { ExportacionesDeLaEmpresa, SIN_NOMBRE, aFecha } from './exportaciones';

const RUTA = `${API}/rep/administracion/exportaciones`;
const esLista = (r: HttpRequest<unknown>) => r.url === RUTA;
const PERMISO = 'rep.exportaciones.administrar';
const PERMISOS = [{ permiso: PERMISO, limite: null }];

const ANA = '3f2b8c1e-7a4d-4c0a-9e51-0b6d2f8a1c34';
const LUIS = '7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f';
const S1 = '0b6d2f8a-1c34-4c0a-9e51-3f2b8c1e7a4d';
const S2 = '1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d';

const fila = (n: number, extra: object = {}) => ({
  id: `e-${n}`,
  reporte: 'ventas',
  titulo: 'Ventas',
  formato: 'xlsx',
  estado: 'lista',
  filas: 12,
  solicitadoEn: '2026-12-20T16:00:00Z',
  terminadoEn: '2026-12-20T16:01:00Z',
  venceEn: '2026-12-21T16:01:00Z',
  solicitoId: ANA,
  sucursalId: S1,
  alcance: 'sucursal',
  ...extra,
});
const pag = (datos: object[], total = datos.length, pagina = 1) => ({
  datos,
  pagina,
  tamano: 50,
  total,
});

/** Los nombres que la pantalla pide para los combos y las columnas. */
function responderNombres(ctl: HttpTestingController): void {
  ctl
    .expectOne((r) => r.url === `${API}/core/usuarios`)
    .flush({
      datos: [
        { id: ANA, nombre: 'Ana Pérez', nombreAcceso: 'ana' },
        { id: LUIS, nombre: 'Luis Gómez', nombreAcceso: 'luis' },
      ],
      pagina: 1,
      tamano: 200,
      total: 2,
    });
  ctl
    .expectOne((r) => r.url === `${API}/core/sucursales`)
    .flush({
      datos: [
        { id: S1, nombre: 'Centro', codigo: 'S1' },
        { id: S2, nombre: 'Norte', codigo: 'S2' },
      ],
      pagina: 1,
      tamano: 200,
      total: 2,
    });
  ctl
    .expectOne((r) => r.url === `${API}/rep`)
    .flush({
      hoy: '2026-12-26',
      datos: [
        { reporte: 'ventas', titulo: 'Ventas' },
        { reporte: 'margenes', titulo: 'Márgenes' },
      ],
    });
}

async function montar(permisos = PERMISOS) {
  const ctl = configurar([], { banderas: { rep: true } });
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(ExportacionesDeLaEmpresa);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** Monta y responde la primera consulta y los nombres. */
async function abierta(datos: object[] = [fila(1)], total?: number) {
  const m = await montar();
  const q = m.ctl.expectOne(esLista);
  q.flush(pag(datos, total));
  responderNombres(m.ctl);
  await asentar(m.f);
  return { ...m, primera: q };
}

const consultar = (el: HTMLElement) =>
  (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
const fecha = (el: HTMLElement, i: number) =>
  el.querySelectorAll('app-campo-fecha ui-campo input:not([type="date"])')[i];
const celdas = (el: HTMLElement, i: number) =>
  Array.from(
    el.querySelectorAll('.cuerpo [role="row"]')[i].querySelectorAll('[role="gridcell"]'),
  ).map((c) => (c.textContent ?? '').trim());

describe('Administración > Exportaciones (IT-892; SPEC-REP-001 §6.1 punto 4)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('abre con los últimos 31 días, 50 filas por página y sin ningún otro filtro', async () => {
    const { ctl, f, primera } = await (async () => {
      const m = await montar();
      const q = m.ctl.expectOne(esLista);
      return { ...m, primera: q };
    })();
    const p = primera.request.params;
    expect(primera.request.method).toBe('GET');
    expect(p.get('hasta')).toBe(aFecha(new Date()));
    const dias =
      (Date.parse(p.get('hasta')! + 'T00:00:00Z') - Date.parse(p.get('desde')! + 'T00:00:00Z')) /
        86_400_000 +
      1;
    expect(dias).toBe(31);
    expect(p.get('pagina')).toBe('1');
    expect(p.get('tamano')).toBe('50');
    for (const k of ['usuario', 'sucursal', 'estado', 'reporte', 'empresaId', 'sucursalId'])
      expect(p.has(k)).toBe(false);
    primera.flush(pag([]));
    responderNombres(ctl);
    await asentar(f);
  });

  it('muestra Solicitada, Usuario, Sucursal, Reporte, Formato, Estado y Vence con nombres, nunca identificadores', async () => {
    const { el } = await abierta([
      fila(1),
      fila(2, {
        solicitoId: 'ya-no-existe',
        sucursalId: 'tampoco',
        estado: 'fallida',
        formato: 'pdf',
        venceEn: null,
      }),
    ]);
    const encabezados = Array.from(el.querySelectorAll('[role="columnheader"]')).map((c) =>
      (c.textContent ?? '').trim(),
    );
    expect(encabezados).toEqual([
      'Solicitada',
      'Usuario',
      'Sucursal',
      'Reporte',
      'Formato',
      'Estado',
      'Vence',
    ]);
    const [primera, segunda] = [celdas(el, 0), celdas(el, 1)];
    expect(primera.slice(1, 6)).toEqual([
      'Ana Pérez',
      'Centro',
      'Ventas',
      'Hoja de cálculo',
      'Lista',
    ]);
    expect(segunda.slice(1, 7)).toEqual([
      SIN_NOMBRE.usuario,
      SIN_NOMBRE.sucursal,
      'Ventas',
      'PDF',
      'Falló',
      '—',
    ]);
    expect(el.textContent).not.toContain('ya-no-existe');
    expect(el.textContent).not.toContain(ANA);
  });

  it('solo se ve: no hay descarga, ni filtros guardados, y solo se hacen GET', async () => {
    const { ctl, el } = await abierta([fila(1)]);
    const textos = Array.from(el.querySelectorAll('button')).map((b) =>
      (b.textContent ?? '').toLowerCase(),
    );
    for (const prohibido of ['descargar', 'eliminar', 'borrar', 'cancelar'])
      expect(textos.some((t) => t.includes(prohibido))).toBe(false);
    expect(el.querySelector('[data-descargar]')).toBeNull();
    ctl.expectNone((r) => r.method !== 'GET');
    ctl.expectNone((r) => r.url.includes('/archivo'));
  });

  it('50 filas en la página y Primero/Anterior/Siguiente/Último piden la página con los mismos filtros', async () => {
    const cincuenta = Array.from({ length: 50 }, (_, i) => fila(i + 1));
    const { ctl, f, el, primera } = await abierta(cincuenta, 120);
    expect(el.querySelectorAll('.cuerpo [role="row"]')).toHaveLength(50);
    expect(el.querySelector('[data-resumen]')?.textContent).toContain('Página 1 de 3 · 120');
    (el.querySelector('[data-siguiente]') as HTMLButtonElement).click();
    await asentar(f);
    const s = ctl.expectOne(esLista);
    expect(s.request.params.get('pagina')).toBe('2');
    expect(s.request.params.get('desde')).toBe(primera.request.params.get('desde'));
    s.flush(pag(cincuenta, 120, 2));
    await asentar(f);
    (el.querySelector('[data-ultimo]') as HTMLButtonElement).click();
    await asentar(f);
    const u = ctl.expectOne(esLista);
    expect(u.request.params.get('pagina')).toBe('3');
    u.flush(pag(cincuenta.slice(0, 20), 120, 3));
    await asentar(f);
    (el.querySelector('[data-primero]') as HTMLButtonElement).click();
    await asentar(f);
    expect(ctl.expectOne(esLista).request.params.get('pagina')).toBe('1');
  });

  it('cada filtro viaja al consultar y al volver a «Todos» deja de viajar', async () => {
    const { ctl, f, el } = await abierta();
    await elegirOpcion(() => asentar(f), el, 'Usuario', 'Luis Gómez');
    await elegirOpcion(() => asentar(f), el, 'Sucursal', 'Norte');
    await elegirOpcion(() => asentar(f), el, 'Estado', 'Caducó');
    await elegirOpcion(() => asentar(f), el, 'Reporte', 'Márgenes');
    consultar(el);
    await asentar(f);
    const q = ctl.expectOne(esLista);
    expect(q.request.params.get('usuario')).toBe(LUIS);
    expect(q.request.params.get('sucursal')).toBe(S2);
    expect(q.request.params.get('estado')).toBe('caducada');
    expect(q.request.params.get('reporte')).toBe('margenes');
    q.flush(pag([]));
    await asentar(f);

    await elegirOpcion(() => asentar(f), el, 'Usuario', 'Todos');
    await elegirOpcion(() => asentar(f), el, 'Sucursal', 'Todas');
    await elegirOpcion(() => asentar(f), el, 'Estado', 'Todos');
    await elegirOpcion(() => asentar(f), el, 'Reporte', 'Todos');
    consultar(el);
    await asentar(f);
    const t = ctl.expectOne(esLista);
    for (const k of ['usuario', 'sucursal', 'estado', 'reporte'])
      expect(t.request.params.has(k)).toBe(false);
    expect(t.request.params.has('desde')).toBe(true);
    t.flush(pag([fila(1)]));
  });

  it('«Quitar filtros» deja todo en «Todos», también el periodo, y pide la lista sin filtrar', async () => {
    const { ctl, f, el } = await abierta();
    await elegirOpcion(() => asentar(f), el, 'Estado', 'Lista');
    (el.querySelector('[data-quitar-filtros]') as HTMLButtonElement).click();
    await asentar(f);
    const q = ctl.expectOne(esLista);
    expect(q.request.params.keys().sort()).toEqual(['pagina', 'tamano']);
    q.flush(pag([fila(1), fila(2)]));
    await asentar(f);
    expect(el.querySelector('[data-quitar-filtros]')).toBeNull();
    expect(el.querySelectorAll('.cuerpo [role="row"]')).toHaveLength(2);
  });

  it('las fechas se escriben y se validan: una sola, al revés, mal escrita o de más de 366 días no consulta', async () => {
    const { ctl, f, el } = await abierta();
    for (const [desde, hasta, aviso] of [
      ['2026-12-01', '', 'Escribe también esta fecha'],
      ['', '2026-12-01', 'Escribe también esta fecha'],
      ['2026-12-10', '2026-12-01', 'no puede ser antes'],
      ['2026-13-40', '2026-12-01', 'AAAA-MM-DD'],
      ['2025-01-01', '2026-12-01', '366 días'],
    ]) {
      escribir(fecha(el, 0), desde);
      escribir(fecha(el, 1), hasta);
      await asentar(f);
      consultar(el);
      await asentar(f);
      ctl.expectNone(esLista);
      expect(el.textContent).toContain(aviso);
    }
    // Un año completo sí se pide.
    escribir(fecha(el, 0), '2025-12-01');
    escribir(fecha(el, 1), '2026-11-30');
    await asentar(f);
    consultar(el);
    await asentar(f);
    const q = ctl.expectOne(esLista);
    expect(q.request.params.get('desde')).toBe('2025-12-01');
    expect(q.request.params.get('hasta')).toBe('2026-11-30');
    q.flush(pag([]));
  });

  it('un error del servidor se dice y se puede reintentar', async () => {
    const m = await montar();
    m.ctl
      .expectOne(esLista)
      .flush(
        { codigo: 'core.permiso.denegado', mensaje: 'x' },
        { status: 403, statusText: 'Forbidden' },
      );
    responderNombres(m.ctl);
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(esLista).flush(pag([]));
  });

  it('sin rep.exportaciones.administrar no pide nada y lo dice', async () => {
    const sin = await montar([{ permiso: 'core.usuario.administrar', limite: null }]);
    sin.ctl.expectNone(esLista);
    sin.ctl.expectNone((r) => r.url === `${API}/rep`);
    expect(sin.el.textContent).toContain('No tienes permiso para ver las exportaciones');
  });

  it('axe sin violaciones', async () => {
    const { el } = await abierta([fila(1), fila(2, { estado: 'pendiente' })]);
    expect(await violacionesAxe(el)).toEqual([]);
  });
});

@Component({ template: '<p>subsección</p>' })
class Subseccion {}

describe('Administración > Exportaciones en el menú (IT-892)', () => {
  afterEach(limpiar);

  async function menu(banderas: { rep?: boolean }, ...codigos: string[]) {
    const ctl = configurar(
      [
        {
          path: 'administracion',
          component: Administracion,
          children: [
            { path: 'usuarios', component: Subseccion },
            { path: 'exportaciones', component: Subseccion },
          ],
        },
      ],
      { banderas },
    );
    await conSesion(
      ctl,
      codigos.map((permiso) => ({ permiso, limite: null })),
    );
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/administracion');
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
    const el = harness.routeNativeElement as HTMLElement;
    el.querySelector<HTMLButtonElement>('[data-mas-opciones]')?.click();
    harness.detectChanges();
    return Array.from(
      el.querySelectorAll('nav[aria-label="Subsecciones de administración"] a'),
    ).map((a) => a.textContent?.trim());
  }

  it('sin el permiso no aparece', async () => {
    expect(await menu({ rep: true }, 'core.usuario.administrar')).not.toContain('Exportaciones');
  });

  it('con el permiso y la interfaz de REP aparece; con la bandera rep apagada, no', async () => {
    expect(await menu({ rep: true }, 'core.usuario.administrar', PERMISO)).toContain(
      'Exportaciones',
    );
    limpiar();
    TestBed.resetTestingModule();
    expect(await menu({ rep: false }, 'core.usuario.administrar', PERMISO)).not.toContain(
      'Exportaciones',
    );
  });

  it('la ruta es de carga diferida y lleva la guardia del permiso', async () => {
    configurar();
    const hija = routes
      .find((r) => r.path === 'administracion')
      ?.children?.find((c) => c.path === 'exportaciones');
    expect(hija?.canActivate).toHaveLength(1);
    expect(await (hija?.loadComponent as () => Promise<unknown>)()).toBe(ExportacionesDeLaEmpresa);
  });
});
