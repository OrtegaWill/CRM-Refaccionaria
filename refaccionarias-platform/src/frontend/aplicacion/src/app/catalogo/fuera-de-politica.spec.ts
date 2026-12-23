import type { PrecioFueraDePolitica } from '@nucleo/catalogo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { FueraDePolitica, TEXTO_MOTIVO, importeONada, textoDeMotivo } from './fuera-de-politica';
import { PreciosDeSucursal } from './precios-sucursal';

const PS = `${API}/cat/precios-sucursal`;
const FUERA = `${PS}/fuera-de-politica?pagina=1&tamano=50`;
const LISTA = {
  id: 'lista-f',
  clave: 'MAY',
  nombre: 'Mayoreo ficticio',
  descripcion: null,
  monedaId: 'mxn',
  activa: true,
  version: 1,
};
const futuro = new Date(Date.now() + 12 * 86_400_000).toISOString();
const pasado = new Date(Date.now() - 12 * 86_400_000).toISOString();
const RANGO: PrecioFueraDePolitica = {
  id: 'fp-1',
  conceptoId: 'conc-7',
  listaPrecioId: 'lista-f',
  importe: 2417.63,
  vigenteDesde: pasado,
  vigenteHasta: null,
  evaluadoEn: new Date().toISOString(),
  precioEmpresa: 2210.37,
  rango: { minimo: 2143.06, maximo: 2321.89 },
  motivo: 'fueraDeRango',
  concepto: { codigo: 'FIC-707', nombre: 'Balata ficticia' },
};
const SIN_POLITICA: PrecioFueraDePolitica = {
  ...RANGO,
  id: 'fp-2',
  conceptoId: 'conc-8',
  importe: 381.47,
  precioEmpresa: null,
  rango: null,
  motivo: 'sinPolitica',
  vigenteDesde: futuro,
  concepto: { codigo: 'FIC-808', nombre: 'Filtro ficticio' },
};
const SIN_EMPRESA: PrecioFueraDePolitica = {
  ...SIN_POLITICA,
  id: 'fp-3',
  conceptoId: 'conc-9',
  listaPrecioId: 'lista-desconocida',
  importe: 59.13,
  motivo: 'sinPrecioEmpresa',
  vigenteDesde: pasado,
  concepto: { codigo: 'FIC-909', nombre: 'Banda ficticia' },
};
const TODOS = ['cat.precio.consultar', 'cat.precio_sucursal.administrar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const filaDe = (el: HTMLElement, codigo: string) =>
  [...el.querySelectorAll<HTMLElement>('.cuerpo [role="row"]')].find((t) =>
    t.textContent?.includes(codigo),
  ) as HTMLElement;

async function montar(p = TODOS) {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(PreciosDeSucursal);
  f.detectChanges();
  ctl.expectOne(`${API}/cat/listas-precio?pagina=1&tamano=200`).flush(pagina([LISTA]));
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  return { f, ctl, el };
}
type Montado = Awaited<ReturnType<typeof montar>>;

function irAFuera(m: Montado) {
  (m.f.componentInstance as unknown as { vista: { set(v: string): void } }).vista.set('fuera');
}

async function conFuera(m: Montado, filas: PrecioFueraDePolitica[]) {
  irAFuera(m);
  await asentar(m.f);
  m.ctl.expectOne(FUERA).flush(pagina(filas));
  await asentar(m.f);
}

describe('textos de motivo (IT-622; SPEC-CAT-002 DV2-12)', () => {
  it('cada motivo tiene su propio texto en español y un código desconocido no sale crudo', () => {
    expect(textoDeMotivo('sinPolitica')).toBe('Sin política de la empresa para esta lista');
    expect(textoDeMotivo('sinPrecioEmpresa')).toBe('Sin precio de la empresa vigente');
    expect(textoDeMotivo('fueraDeRango')).toBe('Fuera del rango de la política');
    expect(new Set(Object.values(TEXTO_MOTIVO)).size).toBe(3);
    expect(textoDeMotivo('otroMotivo')).toBe('Motivo no reconocido');
    expect(textoDeMotivo('toString')).toBe('Motivo no reconocido');
  });

  it('un nulo se ve vacío, no como 0', () => {
    expect(importeONada(null)).toBe('');
    expect(importeONada(undefined)).toBe('');
    expect(importeONada(0)).not.toBe('');
  });
});

describe('Fuera de política en precios de sucursal (IT-622; SPEC-CAT-002 §5, §6, §9; AC-V2-06)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('sin cat.precio_sucursal.administrar no se ofrece la vista ni se pide la ruta', async () => {
    const m = await montar(['cat.precio.consultar', 'cat.precio.administrar']);
    expect(m.el.textContent).not.toContain('Fuera de política');
    irAFuera(m);
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url.includes('fuera-de-politica'));
    expect(m.el.querySelector('app-fuera-de-politica')).toBeNull();
  });

  it('con el permiso: GET paginado y columnas de la lista; motivos en español, nulos vacíos, sin costo', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Fuera de política');
    await conFuera(m, [RANGO, SIN_POLITICA, SIN_EMPRESA]);
    const t = m.el.textContent ?? '';
    expect(t).toContain('no se aplican');
    expect(t).toContain('No se editan ni se borran');
    expect(t).toContain('un precio nuevo de sucursal no lo resuelve');
    const r = filaDe(m.el, 'FIC-707').textContent ?? '';
    expect(r).toContain('Mayoreo ficticio');
    expect(r).toContain('2,417.63');
    expect(r).toContain('2,210.37');
    expect(r).toContain('2,143.06');
    expect(r).toContain('2,321.89');
    expect(r).toContain('Fuera del rango de la política');
    const s = filaDe(m.el, 'FIC-808').textContent ?? '';
    expect(s).toContain('Sin política de la empresa para esta lista');
    expect(s).not.toContain('0.00');
    const e = filaDe(m.el, 'FIC-909').textContent ?? '';
    expect(e).toContain('Sin precio de la empresa vigente');
    expect(e).toContain('Lista no disponible');
    expect(e).not.toContain('0.00');
    for (const crudo of ['sinPolitica', 'sinPrecioEmpresa', 'fueraDeRango']) {
      expect(t).not.toContain(crudo);
    }
    expect(t.toLowerCase()).not.toContain('costo');
    expect(boton(m.el, 'Editar')).toBeNull();
    expect(boton(m.el, 'Eliminar')).toBeNull();
  });

  it('D2: solo la fila programada ofrece «Cancelar»; todas, «Precio nuevo»', async () => {
    const m = await montar();
    await conFuera(m, [RANGO, SIN_POLITICA, SIN_EMPRESA]);
    expect(m.el.querySelectorAll('[data-precio-nuevo]')).toHaveLength(3);
    expect(m.el.querySelectorAll('[data-cancelar]')).toHaveLength(1);
    expect(filaDe(m.el, 'FIC-808').querySelector('[data-cancelar]')).not.toBeNull();
  });

  it('cancelar el programado: POST /cancelar con clave y relectura de la lista', async () => {
    const m = await montar();
    await conFuera(m, [SIN_POLITICA]);
    (m.el.querySelector('[data-cancelar]') as HTMLElement).click();
    await asentar(m.f);
    const d = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(d, 'Motivo'), 'ya no aplica');
    await asentar(m.f);
    boton(d, 'Cancelar precio')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${PS}/fp-2/cancelar`);
    expect(q.request.body).toEqual({ motivo: 'ya no aplica' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({});
    await asentar(m.f);
    m.ctl.expectOne(FUERA).flush(pagina([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('No hay precios de sucursal fuera de política');
  });

  it('precio nuevo desde la fila: concepto y lista puestos, cuerpo sin sucursalId; al cerrar se relee y la fila resuelta sale', async () => {
    const m = await montar();
    await conFuera(m, [RANGO, SIN_EMPRESA]);
    (filaDe(m.el, 'FIC-707').querySelector('[data-precio-nuevo]') as HTMLElement).click();
    await asentar(m.f);
    expect(panel().textContent).toContain('FIC-707 · Balata ficticia');
    escribir(campoPorEtiqueta(panel(), 'Importe'), '2300.15');
    escribir(campoPorEtiqueta(panel(), 'Motivo'), 'ajuste a la política');
    await asentar(m.f);
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await asentar(m.f);
    const q = m.ctl.expectOne(PS);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      conceptoId: 'conc-7',
      listaPrecioId: 'lista-f',
      importe: 2300.15,
      motivo: 'ajuste a la política',
    });
    expect('sucursalId' in q.request.body).toBe(false);
    q.flush({
      precio: {
        id: 'ps-new',
        sucursalId: 'suc-1',
        conceptoId: 'conc-7',
        listaPrecioId: 'lista-f',
        importe: 2300.15,
        impuestoIncluido: true,
        vigenteDesde: new Date().toISOString(),
        vigenteHasta: null,
        estado: 'activo',
        motivo: 'ajuste a la política',
        creadoPor: { id: 'u-1', nombre: 'Gerente ficticio' },
        creadoEn: new Date().toISOString(),
        cancelado: false,
        concepto: RANGO.concepto,
      },
      anterior: null,
      advertencias: [],
      precioEmpresa: 2210.37,
      rango: RANGO.rango,
    });
    await asentar(m.f);
    boton(panel(), 'Listo')?.click();
    await asentar(m.f);
    m.ctl.expectOne(FUERA).flush(pagina([SIN_EMPRESA]));
    await asentar(m.f);
    expect(m.el.textContent).not.toContain('FIC-707');
    expect(m.el.textContent).toContain('FIC-909');
  });

  it('«Nuevo precio de sucursal» del encabezado, en esta vista, relee la lista de fuera de política', async () => {
    const m = await montar();
    await conFuera(m, [RANGO]);
    boton(m.el, 'Nuevo precio de sucursal')?.click();
    await asentar(m.f);
    boton(panel(), 'Cancelar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(FUERA).flush(pagina([]));
    m.ctl.expectNone((r) => r.url === PS && r.method === 'GET');
    await asentar(m.f);
    expect(m.el.textContent).toContain('No hay precios de sucursal fuera de política');
  });

  it('un error al listar se dice como error, con «Reintentar»', async () => {
    const m = await montar();
    irAFuera(m);
    await asentar(m.f);
    m.ctl.expectOne(FUERA).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('app-fuera-de-politica [data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('No hay precios de sucursal fuera de política');
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(FUERA).flush(pagina([RANGO]));
  });

  it('teclado: la vista se elige con el segmentado y las acciones son botones', async () => {
    const m = await montar();
    const opcion = [...m.el.querySelectorAll('button, [role="radio"]')].find(
      (b) => b.textContent?.trim() === 'Fuera de política',
    ) as HTMLElement;
    expect(opcion).toBeTruthy();
    opcion.click();
    await asentar(m.f);
    m.ctl.expectOne(FUERA).flush(pagina([RANGO]));
    await asentar(m.f);
    const accion = m.el.querySelector('[data-precio-nuevo]') as HTMLButtonElement;
    expect(accion.tagName).toBe('BUTTON');
    expect(accion.getAttribute('aria-label')).toContain('FIC-707');
  });

  it('axe: la lista y el panel de precio nuevo desde una fila', async () => {
    const m = await montar();
    await conFuera(m, [RANGO, SIN_POLITICA]);
    expect(await violacionesAxe(m.el)).toEqual([]);
    (m.el.querySelector('[data-precio-nuevo]') as HTMLElement).click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

describe('IT-810: el foco vuelve a quien abrió el panel aunque la lista se relea', () => {
  afterEach(() => limpiar());
  const pulsarEsc = () =>
    (document.activeElement ?? document.body).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );

  it('IT-810 Nuevo precio desde la fila: con la relectura en vuelo el botón sigue y tiene el foco', async () => {
    const m = await montar();
    await conFuera(m, [RANGO]);
    const abridor = m.el.querySelector('[data-precio-nuevo]') as HTMLElement;
    abridor.focus();
    abridor.click();
    await asentar(m.f);
    pulsarEsc();
    await asentar(m.f);
    const relectura = m.ctl.expectOne(FUERA);
    expect(abridor.isConnected, 'con la relectura en vuelo, el botón de la fila ya no está').toBe(
      true,
    );
    expect(document.activeElement, 'con la relectura en vuelo, el foco no está en el botón').toBe(
      abridor,
    );
    relectura.flush(pagina([RANGO]));
    await asentar(m.f);
    expect(document.activeElement, 'tras la relectura, el foco no está en el botón').toBe(abridor);
    m.ctl.verify();
  });
});

describe('IT-810 (b): al cambiar de página, la tabla queda sin las filas anteriores mientras carga', () => {
  afterEach(() => limpiar());
  it('IT-810 (b) fuera de política: otra página pide la lista y las filas anteriores no se quedan', async () => {
    const m = await montar();
    await conFuera(m, [RANGO]);
    // El `irA` de la pantalla padre pagina su propia tabla; el de la lista fuera de política es el del hijo.
    const hijo = m.f.debugElement.query(By.directive(FueraDePolitica))
      .componentInstance as unknown as { irA(n: number): void };
    hijo.irA(2);
    await asentar(m.f);
    const pedida = m.ctl.expectOne(`${PS}/fuera-de-politica?pagina=2&tamano=50`);
    expect(
      m.el.querySelector('[data-precio-nuevo]'),
      'con otra página en vuelo, la fila anterior sigue',
    ).toBeNull();
    pedida.flush(pagina([]));
    await asentar(m.f);
    m.ctl.verify();
  });
});
