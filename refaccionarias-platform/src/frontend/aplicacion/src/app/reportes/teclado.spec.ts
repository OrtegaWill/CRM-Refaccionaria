import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { vi } from 'vitest';
import { SesionServicio } from '@nucleo';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  capa,
  configurar,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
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

/**
 * Teclado completo en Reportes (IT-950; NFR-USA-01, diseno-interfaz.md §7 y §9, SPEC-REP-001 §6.1). Patrón de
 * `credito/teclado.spec.ts`. Equivalencia, no verificación directa: jsdom no simula Tab ni Enter sobre un botón; (a) «se
 * activa con Enter» queda garantizado por ser un BUTTON nativo, (b) el orden de Tab se verifica como orden del DOM y
 * (c) Enter en un campo es el evento `submit` del formulario. Sin esperas fijas. Datos ficticios; sin cambios de producto.
 */
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
const TALLER = '/api/v1/rep/taller';
const DATOS_TALLER = {
  hoy: '2030-06-15',
  periodo: { desde: '2030-06-01', hasta: '2030-06-15', zona: 'America/Mexico_City' },
  generadoEn: '2030-06-15T18:00:00Z',
  moneda: 'USD',
  abiertas: [{ estado: 'recibida', total: 2 }],
  terminadas: 2,
  pendientes: { numero: 0, elementos: [] },
  cumplimiento: { numerador: 2, denominador: 3, razon: 0.6667 },
  avisos: [],
};

/**
 * Con la lista vacía el panel de exportaciones muestra un estado vacío sin acción y el Design System lo rechaza
 * (diseno-interfaz.md §4): defecto de producto reportado al coordinador; aquí siempre hay una exportación.
 */
const EXPORTACION = {
  id: 'e-1',
  reporte: 'ventas',
  titulo: 'Ventas por periodo',
  filtros: {},
  formato: 'xlsx',
  estado: 'lista',
  solicitadoEn: '2026-12-03T10:00:00-06:00',
};

async function montar(url: string, concedidos: string[], banderas: Record<string, boolean> = {}) {
  const ctl = configurar(rutasReportes, { banderas: { rep: true, ...banderas } });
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

const enfocables = (raiz: ParentNode) =>
  Array.from(raiz.querySelectorAll<HTMLElement>(FOCALIZABLES));
const sinTabindexPositivo = (raiz: ParentNode) =>
  Array.from(raiz.querySelectorAll('[tabindex]')).filter(
    (e) => Number(e.getAttribute('tabindex')) > 0,
  );
const esc = (raiz: HTMLElement) =>
  raiz.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );
/** Posición de `a` antes que `b` en el orden del documento (el de Tab sin tabindex positivo). */
const antes = (a: Element, b: Element) =>
  !!(a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING);

describe('Teclado en Reportes (IT-950; NFR-USA-01, diseno-interfaz §7 y §9)', () => {
  afterEach(() => {
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    vi.restoreAllMocks();
    limpiar();
  });

  async function conVentas() {
    const m = await montar(`/reportes/ventas?desde=2026-12-01&hasta=2026-12-07`, [
      'rep.ventas.consultar',
    ]);
    m.ctl.match((r) => r.url === `${REP}/ventas`).forEach((q) => q.flush(VENTAS_POR_DIA));
    await asentar(m.f);
    return m;
  }

  it('NFR-USA-01: filtros y exportar son controles nativos, sin tabindex positivo y con Consultar al final de los filtros', async () => {
    const { el } = await conVentas();
    expect(sinTabindexPositivo(el)).toEqual([]);
    const form = el.querySelector('form.filtros') as HTMLFormElement;
    const enForm = enfocables(form);
    expect(enForm.length).toBeGreaterThan(3);
    const consultar = el.querySelector('[data-consultar]') as HTMLButtonElement;
    expect(consultar.tagName).toBe('BUTTON');
    expect(consultar.type).toBe('submit');
    expect(enForm[enForm.length - 1]).toBe(consultar);
    const exportar = Array.from(el.querySelectorAll<HTMLElement>('[data-exportar]'));
    expect(exportar.length).toBe(2);
    exportar.forEach((b) => expect(b.tagName).toBe('BUTTON'));
    // Orden del documento: «Todos los reportes», Exportar, «Mis exportaciones», filtros, Consultar.
    const orden = enfocables(el);
    const pos = (n: Element) => orden.indexOf(n as HTMLElement);
    expect(pos(el.querySelector('[data-todos]')!)).toBeLessThan(pos(exportar[0]));
    expect(pos(exportar[exportar.length - 1])).toBeLessThan(
      pos(el.querySelector('[data-mis-exportaciones]')!),
    );
    expect(pos(el.querySelector('[data-mis-exportaciones]')!)).toBeLessThan(pos(enForm[0]));
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('NFR-USA-01: Enter en un campo de filtro envía el formulario y consulta con el filtro escrito', async () => {
    const { ctl, el, f } = await conVentas();
    const form = el.querySelector('form.filtros') as HTMLFormElement;
    const marca = Array.from(form.querySelectorAll('ui-campo'))
      .find((c) => (c.textContent ?? '').includes('Marca'))!
      .querySelector('input') as HTMLInputElement;
    marca.focus();
    marca.value = 'MARCA-X';
    marca.dispatchEvent(new Event('input', { bubbles: true }));
    await asentar(f);
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await asentar(f);
    const q = ctl.match((r) => r.url === `${REP}/ventas`);
    expect(q.length).toBe(1);
    expect(q[0].request.params.get('marca')).toBe('MARCA-X');
    q[0].flush(VENTAS_POR_DIA);
  });

  it('NFR-USA-01: «Mis exportaciones» se abre con su botón nativo, Esc cierra y devuelve el foco', async () => {
    const { ctl, el, f } = await conVentas();
    const abre = el.querySelector('[data-mis-exportaciones]') as HTMLButtonElement;
    expect(abre.tagName).toBe('BUTTON');
    abre.focus();
    abre.click();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${REP}/exportaciones`)
      .flush({ datos: [EXPORTACION], pagina: 1, tamano: 20, total: 1 });
    await asentar(f);
    const panel = capa().querySelector('.ui-panel-lateral') as HTMLElement;
    expect(panel).not.toBeNull();
    expect(sinTabindexPositivo(panel)).toEqual([]);
    expect(await violacionesAxe(panel)).toEqual([]);
    esc(capa().querySelector('[role="dialog"]') as HTMLElement);
    await vi.waitFor(() => {
      expect(capa().querySelector('.ui-panel-lateral')).toBeNull();
      expect(document.activeElement).toBe(abre);
    });
  });

  it('NFR-USA-01: el panel de exportaciones con una lista deja la descarga como botón nativo, sin tabindex positivo', async () => {
    const { ctl, el, f } = await conVentas();
    (el.querySelector('[data-mis-exportaciones]') as HTMLButtonElement).click();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${REP}/exportaciones`)
      .flush({ datos: [EXPORTACION], pagina: 1, tamano: 20, total: 1 });
    await asentar(f);
    const panel = capa().querySelector('.ui-panel-lateral') as HTMLElement;
    const d = panel.querySelector('[data-descargar]') as HTMLButtonElement;
    expect(d.tagName).toBe('BUTTON');
    expect(sinTabindexPositivo(panel)).toEqual([]);
    expect(await violacionesAxe(panel)).toEqual([]);
  });

  it('NFR-USA-01: el panel del taller: Desde, Hasta, atajos y Consultar en ese orden, nativos, axe limpio; Enter envía', async () => {
    const { ctl, el, f } = await montar('/reportes', ['rep.taller.consultar'], { taller: true });
    ctl
      .match((r) => r.url === TALLER || r.urlWithParams.startsWith(TALLER))
      .forEach((q) => q.flush(DATOS_TALLER));
    await asentar(f);
    const panel = el.querySelector('[data-panel-taller]') as HTMLElement;
    expect(panel).not.toBeNull();
    expect(sinTabindexPositivo(panel)).toEqual([]);
    const form = panel.querySelector('form.filtros') as HTMLFormElement;
    const lista = enfocables(form);
    const consultar = panel.querySelector('[data-consultar-taller]') as HTMLButtonElement;
    expect(consultar.type).toBe('submit');
    expect(lista[lista.length - 1]).toBe(consultar);
    const etiquetas = Array.from(form.querySelectorAll('ui-campo')).map((c) =>
      (c.textContent ?? '').trim(),
    );
    expect(etiquetas[0]).toContain('Desde');
    expect(etiquetas[1]).toContain('Hasta');
    const atajos = Array.from(form.querySelectorAll('[data-atajo]'));
    expect(atajos.length).toBeGreaterThan(0);
    atajos.forEach((a) => expect(a.tagName).toBe('BUTTON'));
    expect(antes(form.querySelectorAll('ui-campo')[1], atajos[0])).toBe(true);
    expect(antes(atajos[atajos.length - 1], consultar)).toBe(true);
    expect(await violacionesAxe(panel)).toEqual([]);
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    await asentar(f);
    const q = ctl.match((r) => r.url === TALLER || r.urlWithParams.startsWith(TALLER));
    expect(q.length).toBe(1);
    q[0].flush(DATOS_TALLER);
  });
});
