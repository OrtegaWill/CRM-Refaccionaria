import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  campoPorEtiqueta,
  configurar,
  escribir,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  DEF_EXISTENCIAS,
  DEF_MARGENES,
  DEF_VENTAS,
  LISTA,
  MARGENES,
  REP,
  VENTAS_POR_DIA,
} from './datos-de-prueba';
import { rutasReportes } from './rutas';

const PERIODO = 'desde=2026-12-01&hasta=2026-12-07';

async function montar(
  url: string,
  concedidos: string[],
  lista = LISTA(DEF_VENTAS, DEF_MARGENES, DEF_EXISTENCIAS),
) {
  const ctl = configurar(rutasReportes, { banderas: { rep: true } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const nav = h.navigateByUrl(url);
  // La ruta se carga con una importación diferida: se espera a que pida la lista de reportes.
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
  return {
    h,
    ctl,
    el: h.fixture.nativeElement as HTMLElement,
    f: h.fixture as ComponentFixture<unknown>,
  };
}

const consultas = (ctl: HttpTestingController, reporte = 'ventas') =>
  ctl.match((r) => r.url === `${REP}/${reporte}`);
const unaConsulta = (ctl: HttpTestingController, reporte = 'ventas') => {
  const q = consultas(ctl, reporte);
  expect(q.length).toBe(1);
  return q[0];
};
const porTexto = (el: ParentNode, sel: string, texto: string) =>
  [...el.querySelectorAll<HTMLElement>(sel)].find((x) => (x.textContent ?? '').includes(texto));
const escribirEn = (el: HTMLElement, etiqueta: string, v: string) => {
  const input = [...el.querySelectorAll('label')]
    .find((l) => (l.textContent ?? '').trim().startsWith(etiqueta))
    ?.closest('ui-campo')
    ?.querySelector('input') as HTMLInputElement;
  input.value = v;
  input.dispatchEvent(new Event('input', { bubbles: true }));
};
const enviar = (el: HTMLElement) =>
  el.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
const opcionesPedidas = (ctl: HttpTestingController, filtro = 'vendedorId') =>
  ctl.match((r) => r.url === `${REP}/ventas/opciones/${filtro}`);
const PIDE = ['rep.ventas.consultar'];

describe('Pantalla común de reportes (IT-057, SPEC-REP-001 §6.1)', () => {
  afterEach(limpiar);

  it('CP-REP-50 criterio 1: los totales y el ajuste de redondeo son los del servidor; la pantalla no suma', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush(VENTAS_POR_DIA);
    await asentar(f);
    const total = el.querySelector('tfoot [data-clave="ventaNeta"]')!.textContent!.trim();
    expect(total).toBe('300.33'); // las filas suman 300.30: una pantalla que sumara diría otra cosa
    expect(el.querySelector('tfoot td')!.textContent).toContain('Total de los 2 registros');
    expect(el.querySelector('[data-redondeo]')!.textContent).toContain('Ajuste por redondeo');
    expect(el.querySelector('[data-redondeo]')!.textContent).toContain('0.03');
    expect(el.querySelector('tfoot [data-clave="documentos"]')!.textContent!.trim()).toBe('5');
  });

  it('AC-IT057-5: con la PC en otra fecha y otra zona, «hoy» y los atajos salen de la fecha de la sucursal', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2031-07-15T23:30:00+14:00'));
    try {
      const { ctl, el, f } = await montar('/reportes/ventas', PIDE);
      const pedido = unaConsulta(ctl).request.params;
      expect([pedido.get('desde'), pedido.get('hasta')]).toEqual(['2026-12-03', '2026-12-03']);
      for (const [atajo, desde, hasta] of [
        ['Ayer', '2026-12-02', '2026-12-02'],
        ['Esta semana', '2026-11-30', '2026-12-03'],
        ['Este mes', '2026-12-01', '2026-12-03'],
        ['Mes anterior', '2026-11-01', '2026-11-30'],
      ]) {
        porTexto(el, 'button', atajo)!.click();
        await asentar(f);
        enviar(el);
        await asentar(f);
        const q = consultas(ctl).at(-1)!.request.params;
        expect([atajo, q.get('desde'), q.get('hasta')]).toEqual([atajo, desde, hasta]);
      }
    } finally {
      vi.useRealTimers();
    }
  });

  it('criterio 1: sin ajuste (cero) no hay renglón de redondeo', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush({
      ...VENTAS_POR_DIA,
      totales: { ...VENTAS_POR_DIA.totales, redondeo: 0 },
    });
    await asentar(f);
    expect(el.querySelector('[data-redondeo]')).toBeNull();
  });

  it('criterio 1: un negativo lleva signo y las cifras del servidor se dan con dos decimales', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush({
      ...VENTAS_POR_DIA,
      datos: [{ dia: '2026-12-01', documentos: 1, ventaNeta: -1234.5 }],
      total: 1,
    });
    await asentar(f);
    expect(el.querySelector('tbody td[data-clave="ventaNeta"]')!.textContent!.trim()).toBe(
      '-1,234.50',
    );
  });

  it('criterio 2: sin permiso de costo no hay columna, total ni orden de costo o margen, aunque el servidor los mande', async () => {
    const { ctl, el, f } = await montar(`/reportes/margenes?${PERIODO}&orden=-margen`, [
      'rep.margen.consultar',
    ]);
    const q = unaConsulta(ctl, 'margenes');
    expect(q.request.params.has('orden')).toBe(false); // un orden por margen revelaría el dato
    q.flush(MARGENES);
    await asentar(f);
    const texto = el.textContent!;
    for (const v of ['Costo', 'Margen', '321.12', '178.88', '35.78'])
      expect(texto).not.toContain(v);
    expect(texto).toContain('Venta sin impuesto');
  });

  it('criterio 2: con permiso de costo sí se ven', async () => {
    const { ctl, el, f } = await montar(`/reportes/margenes?${PERIODO}&orden=-margen`, [
      'rep.margen.consultar',
      'cat.costo.consultar',
    ]);
    const q = unaConsulta(ctl, 'margenes');
    expect(q.request.params.get('orden')).toBe('-margen');
    q.flush(MARGENES);
    await asentar(f);
    expect(el.textContent).toContain('178.88');
    expect(porTexto(el, 'th', 'Margen')).toBeTruthy();
  });

  it('criterio 2: sin rep.margen.consultar el reporte de márgenes no está disponible ni se consulta', async () => {
    const { ctl, el } = await montar(`/reportes/margenes?${PERIODO}`, PIDE);
    expect(el.querySelector('[data-no-disponible]')).not.toBeNull();
    expect(consultas(ctl, 'margenes').length).toBe(0);
  });

  it('criterio 3: quien ve solo lo propio no tiene el filtro de vendedor ni manda uno que venga en la dirección', async () => {
    const { ctl, el } = await montar(`/reportes/ventas?${PERIODO}&vendedorId=otra-persona`, [
      'rep.ventas.consultar_propias',
    ]);
    expect(el.textContent).not.toContain('Vendedor');
    expect(unaConsulta(ctl).request.params.has('vendedorId')).toBe(false);
  });

  it('criterio 3: con alcance propio no se piden las opciones de personas', async () => {
    const { ctl } = await montar(`/reportes/ventas?${PERIODO}`, ['rep.ventas.consultar_propias']);
    expect(opcionesPedidas(ctl).length).toBe(0);
  });

  it('selectores: el vendedor se elige de las opciones del servidor y manda su id; nadie escribe un identificador', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    const q = opcionesPedidas(ctl);
    expect(q.length).toBe(1);
    expect(q[0].request.params.get('desde')).toBe('2026-12-01');
    expect(q[0].request.params.get('hasta')).toBe('2026-12-07');
    q[0].flush({ datos: [{ id: 'id-zeta', nombre: 'Persona Zeta' }] });
    consultas(ctl);
    await asentar(f);
    expect(el.textContent).not.toContain('Identificador');
    const sel = el.querySelector<HTMLElement>(
      'app-selector-de-filtro ui-selector [role="combobox"]',
    )!;
    sel.click();
    await asentar(f);
    const op = [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) =>
      (o.textContent ?? '').includes('Persona Zeta'),
    )!;
    op.click();
    await asentar(f);
    enviar(el);
    await asentar(f);
    expect(unaConsulta(ctl).request.params.get('vendedorId')).toBe('id-zeta');
  });

  it('selectores: con el periodo a medio escribir no se piden opciones (el servidor respondía 400); con una fecha completa, sí', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    opcionesPedidas(ctl)[0].flush({ datos: [] });
    consultas(ctl);
    const desde = campoPorEtiqueta(el, 'Desde')!;
    for (const t of ['2', '2026', '2026-1', '2026-12', '2026-12-0']) {
      escribir(desde, t);
      await asentar(f);
    }
    expect(opcionesPedidas(ctl).length).toBe(0);
    escribir(desde, '2026-12-02');
    await asentar(f);
    const q = opcionesPedidas(ctl);
    expect(q.length).toBe(1);
    expect(q[0].request.params.get('desde')).toBe('2026-12-02');
    q[0].flush({ datos: [] });
  });

  it('exportar: un formato que la pantalla no sabe pedir («json») no se ofrece como «Hoja de cálculo»', async () => {
    const lista = LISTA({ ...DEF_VENTAS, formatos: ['json'] as never });
    const { ctl, el } = await montar(`/reportes/ventas?${PERIODO}`, PIDE, lista);
    expect(el.querySelector('[data-exportar]')).toBeNull();
    expect(el.textContent).not.toContain('Hoja de cálculo');
    ctl.match(() => true);
  });

  it('selectores: la búsqueda va al servidor con q', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    opcionesPedidas(ctl)[0].flush({ datos: [] });
    consultas(ctl);
    // Diseño 2026-12: un solo combo; lo escrito se busca en el servidor.
    expect(el.querySelector('app-selector-de-filtro ui-busqueda')).toBeNull();
    const campo = el.querySelector<HTMLInputElement>(
      'app-selector-de-filtro input[role="combobox"]',
    )!;
    campo.focus();
    campo.value = 'zeta';
    campo.dispatchEvent(new Event('input', { bubbles: true }));
    await new Promise((r) => setTimeout(r, 400));
    await asentar(f);
    const q = opcionesPedidas(ctl);
    expect(q.at(-1)!.request.params.get('q')).toBe('zeta');
    q.forEach((x) => x.flush({ datos: [] }));
  });

  it('totales: el título y el tipo del total que no es columna vienen de la definición', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    opcionesPedidas(ctl).forEach((x) => x.flush({ datos: [] }));
    unaConsulta(ctl).flush({
      ...VENTAS_POR_DIA,
      totales: { ...VENTAS_POR_DIA.totales, ticketsAbiertos: 7, sinDefinir: 9 },
    });
    await asentar(f);
    const t = el.querySelector('[data-otros-totales]')!.textContent!;
    expect(t).toContain('Tickets sin cerrar');
    expect(t).toContain('7');
    expect(t).not.toContain('9'); // sin definición no se deduce título ni tipo
  });

  it('totales: un total que el servidor manda nulo se escribe «—», no vacío', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    opcionesPedidas(ctl).forEach((x) => x.flush({ datos: [] }));
    unaConsulta(ctl).flush({
      ...VENTAS_POR_DIA,
      totales: { ...VENTAS_POR_DIA.totales, ventaNeta: null },
    });
    await asentar(f);
    const t = el.querySelector('tfoot td[data-clave="ventaNeta"]')!.textContent!;
    expect(t.trim()).toBe('—');
  });

  it('criterio 3: con el permiso general sí se ofrece y se manda', async () => {
    const { ctl, el } = await montar(`/reportes/ventas?${PERIODO}&vendedorId=v-1`, PIDE);
    expect(porTexto(el, 'label', 'Vendedor')).toBeTruthy();
    expect(unaConsulta(ctl).request.params.get('vendedorId')).toBe('v-1');
  });

  it('criterio 4: cambiar un filtro mientras carga descarta el resultado que ya no le corresponde', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    const a = unaConsulta(ctl);
    escribirEn(el, 'Marca', 'MarcaNueva');
    await asentar(f);
    a.flush(VENTAS_POR_DIA); // llega la respuesta del filtro anterior
    await asentar(f);
    expect(el.querySelector('app-tabla-reporte')).toBeNull();
    expect(el.textContent).not.toContain('300.33');
    enviar(el);
    await asentar(f);
    const b = unaConsulta(ctl);
    expect(b.request.params.get('marca')).toBe('MarcaNueva');
    b.flush({ ...VENTAS_POR_DIA, totales: { ...VENTAS_POR_DIA.totales, ventaNeta: 999.99 } });
    await asentar(f);
    expect(el.querySelector('tfoot [data-clave="ventaNeta"]')!.textContent!.trim()).toBe('999.99');
  });

  it('criterio 4: dos consultas fuera de orden muestran solo la última', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    const a = unaConsulta(ctl);
    enviar(el);
    await asentar(f);
    const b = unaConsulta(ctl);
    b.flush({ ...VENTAS_POR_DIA, totales: { ...VENTAS_POR_DIA.totales, ventaNeta: 777.77 } });
    await asentar(f);
    a.flush(VENTAS_POR_DIA);
    await asentar(f);
    expect(el.querySelector('tfoot [data-clave="ventaNeta"]')!.textContent!.trim()).toBe('777.77');
  });

  it('criterio 4: lo que ya se ve queda atenuado, con aviso, al cambiar un filtro', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush(VENTAS_POR_DIA);
    await asentar(f);
    escribirEn(el, 'Marca', 'X');
    await asentar(f);
    expect(el.querySelector('.visor.atenuada')).not.toBeNull();
    expect(el.querySelector('[data-vencido]')!.textContent).toContain('Pulse «Consultar»');
  });

  it('un error no deja cifras viejas ni ceros: dice el error y ofrece reintentar con los filtros intactos', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush(VENTAS_POR_DIA);
    await asentar(f);
    enviar(el);
    await asentar(f);
    unaConsulta(ctl).flush(
      { codigo: 'rep.consulta.demasiado_amplia' },
      { status: 422, statusText: 'x' },
    );
    await asentar(f);
    expect(el.querySelector('app-tabla-reporte')).toBeNull();
    expect(el.querySelector('[data-error]')!.textContent).toContain('Acota el periodo o exporta');
    expect(el.querySelector('[data-reintentar]')).not.toBeNull();
    expect((el.querySelector('ui-campo input') as HTMLInputElement).value).toBe('2026-12-01');
  });

  it('sin datos: «No hay movimientos del 1 al 7 de diciembre»', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush({
      ...VENTAS_POR_DIA,
      datos: [],
      total: 0,
      totales: { documentos: 0, ventaNeta: 0 },
    });
    await asentar(f);
    expect(el.querySelector('[data-vacio]')!.textContent).toContain(
      'No hay movimientos del 1 al 7 de diciembre.',
    );
  });

  it('periodo excedido con exportable: ofrece Exportar', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush(
      { codigo: 'rep.periodo.excede_maximo', maximoDias: 93, exportable: true },
      { status: 422, statusText: 'x' },
    );
    await asentar(f);
    expect(el.querySelector('[data-exportar-excedido]')).not.toBeNull();
  });

  it('validación: sin fechas no consulta y dice qué falta', async () => {
    const { ctl, el, f } = await montar('/reportes/ventas', PIDE);
    consultas(ctl).forEach((q) => q.flush(VENTAS_POR_DIA)); // al abrir consulta con hoy
    escribirEn(el, 'Desde', '');
    await asentar(f);
    enviar(el);
    await asentar(f);
    expect(el.querySelector('[data-error-filtros]')!.textContent).toContain('Falta: Desde');
    expect(consultas(ctl).length).toBe(0);
  });

  it('atajos: «Mes anterior» pone el mes anterior completo', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush(VENTAS_POR_DIA);
    (el.querySelector('[data-atajo="mesAnterior"]') as HTMLButtonElement).click();
    await asentar(f);
    const [d, h] = [...el.querySelectorAll<HTMLInputElement>('ui-campo input')].slice(0, 2);
    expect(d.value).toMatch(/^\d{4}-\d{2}-01$/);
    expect(h.value >= d.value).toBe(true);
  });

  it('un reporte momentáneo con filtro lógico consulta al abrir, sin periodo', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/existencias',
      PIDE.concat('rep.inventario.consultar'),
    );
    const q = unaConsulta(ctl, 'existencias');
    expect(q.request.params.has('desde')).toBe(false);
    q.flush({ ...VENTAS_POR_DIA, reporte: 'existencias', periodo: null });
    await asentar(f);
    expect(el.querySelector('app-tabla-reporte')).not.toBeNull();
  });

  it('criterio 5: orden desde el encabezado con aria-sort, teclado en filas y RePág', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush({ ...VENTAS_POR_DIA, total: 120 });
    await asentar(f);
    (porTexto(el, 'th button', 'Venta neta') as HTMLButtonElement).click();
    await asentar(f);
    const q = unaConsulta(ctl);
    expect(q.request.params.get('orden')).toBe('ventaNeta');
    q.flush({ ...VENTAS_POR_DIA, total: 120 });
    await asentar(f);
    expect(porTexto(el, 'th', 'Venta neta')!.getAttribute('aria-sort')).toBe('ascending');
    const cuerpo = el.querySelector('tbody')!;
    const filas = cuerpo.querySelectorAll<HTMLElement>('tr');
    expect(filas[0].tabIndex).toBe(0);
    expect(filas[1].tabIndex).toBe(-1);
    filas[0].focus();
    filas[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    await asentar(f);
    expect(document.activeElement).toBe(filas[1]);
    filas[1].dispatchEvent(new KeyboardEvent('keydown', { key: 'PageDown', bubbles: true }));
    await asentar(f);
    expect(unaConsulta(ctl).request.params.get('pagina')).toBe('2');
  });

  it('H-1 (SPEC-REP-001 §6.1 puntos 1 y 6): cambiar «Agrupar por» quita el orden de la columna que ya no existe; no sale 422', async () => {
    const { ctl, el, f, h } = await montar(
      `/reportes/ventas?${PERIODO}&agrupar=vendedor&orden=vendedor`,
      PIDE,
    );
    unaConsulta(ctl).flush({ ...VENTAS_POR_DIA });
    await asentar(f);
    const agrupar = h.fixture.debugElement
      .queryAll(By.css('ui-selector'))
      .find((d) => (d.nativeElement as HTMLElement).textContent?.includes('Agrupar por'))!;
    agrupar.triggerEventHandler('valorChange', 'dia');
    await asentar(f);
    enviar(el);
    await asentar(f);
    const q = unaConsulta(ctl);
    expect(q.request.params.get('agrupar')).toBe('dia');
    expect(q.request.params.has('orden')).toBe(false);
  });

  it('ir de un reporte a otro reinicia la pantalla y pide el nuevo', async () => {
    const { ctl, el, f, h } = await montar(
      `/reportes/ventas?${PERIODO}`,
      PIDE.concat('rep.inventario.consultar'),
    );
    unaConsulta(ctl).flush(VENTAS_POR_DIA);
    await asentar(f);
    await h.navigateByUrl('/reportes/existencias');
    await asentar(f);
    ctl.match((r) => r.url === REP).forEach((q) => q.flush(LISTA(DEF_VENTAS, DEF_EXISTENCIAS)));
    await asentar(f);
    expect(el.querySelector('#titulo-reporte')!.textContent).toContain('Existencias y valuación');
    expect(unaConsulta(ctl, 'existencias').request.params.has('desde')).toBe(false);
    expect(el.textContent).not.toContain('300.33');
  });

  it('criterio 5: accesible (axe), con resultados', async () => {
    const { ctl, el, f } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    unaConsulta(ctl).flush(VENTAS_POR_DIA);
    await asentar(f);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('diseño 2026-12: las fechas del periodo tienen calendario y se escriben', async () => {
    const { ctl, el } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    expect(el.querySelectorAll('app-campo-fecha').length).toBe(2);
    const cal = el.querySelector<HTMLInputElement>('app-campo-fecha [data-calendario]')!;
    expect(cal.type).toBe('date');
    expect(cal.value).toBe('2026-12-01');
    ctl.match(() => true);
  });

  it('diseño 2026-12: «Quitar filtros» regresa todo a «Todos» y consulta con el mismo periodo', async () => {
    const { ctl, el, f } = await montar(
      `/reportes/ventas?${PERIODO}&marca=Acme&vendedorId=v-1`,
      PIDE,
    );
    opcionesPedidas(ctl).forEach((x) => x.flush({ datos: [] }));
    const a = unaConsulta(ctl);
    expect(a.request.params.get('marca')).toBe('Acme');
    a.flush(VENTAS_POR_DIA);
    await asentar(f);
    el.querySelector<HTMLButtonElement>('[data-quitar-filtros]')!.click();
    await asentar(f);
    opcionesPedidas(ctl).forEach((x) => x.flush({ datos: [] }));
    const b = unaConsulta(ctl);
    expect(b.request.params.has('marca')).toBe(false);
    expect(b.request.params.has('vendedorId')).toBe(false);
    expect(b.request.params.get('desde')).toBe('2026-12-01');
    expect(b.request.params.get('hasta')).toBe('2026-12-07');
    b.flush(VENTAS_POR_DIA);
    await asentar(f);
    // Sin filtros puestos el botón ya no aparece.
    expect(el.querySelector('[data-quitar-filtros]')).toBeNull();
  });

  it('diseño 2026-12: sin filtros puestos no se ofrece «Quitar filtros»', async () => {
    const { ctl, el } = await montar(`/reportes/ventas?${PERIODO}`, PIDE);
    expect(el.querySelector('[data-quitar-filtros]')).toBeNull();
    ctl.match(() => true);
  });
});
