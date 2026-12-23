import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PRESENTADOR_DE_AUTORIZACION } from '@nucleo';
import type { PrecioDeSucursal } from '@nucleo/catalogo';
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
import { crearPresentador } from '../autorizacion/presentador';
import { PreciosDeSucursal, estadoDePrecioDeSucursal } from './precios-sucursal';

const PS = `${API}/cat/precios-sucursal`;
const LISTA = {
  id: 'lista-a',
  clave: 'MOS',
  nombre: 'Lista ficticia',
  descripcion: null,
  monedaId: 'mxn',
  activa: true,
  version: 1,
};
const futuro = new Date(Date.now() + 10 * 86_400_000).toISOString();
const pasado = new Date(Date.now() - 10 * 86_400_000).toISOString();
const VIGENTE: PrecioDeSucursal = {
  id: 'ps-1',
  sucursalId: 'suc-1',
  conceptoId: 'conc-1',
  listaPrecioId: 'lista-a',
  importe: 96.4,
  impuestoIncluido: true,
  vigenteDesde: pasado,
  vigenteHasta: null,
  estado: 'activo',
  motivo: 'competencia',
  creadoPor: { id: 'u-1', nombre: 'Gerente ficticio' },
  creadoEn: pasado,
  cancelado: false,
  concepto: { codigo: 'FIC-001', nombre: 'Pieza ficticia' },
};
const PROGRAMADO: PrecioDeSucursal = {
  ...VIGENTE,
  id: 'ps-2',
  importe: 98.15,
  vigenteDesde: futuro,
};
const CANCELADO: PrecioDeSucursal = {
  ...PROGRAMADO,
  id: 'ps-3',
  estado: 'cancelado',
  cancelado: true,
};
const TODOS = ['cat.precio.consultar', 'cat.precio_sucursal.administrar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperar = (ms = 20) => new Promise<void>((r) => setTimeout(r, ms));
const RESPUESTA = {
  precio: { ...VIGENTE, id: 'ps-9', importe: 97.25 },
  anterior: null,
  advertencias: [],
  precioEmpresa: 100.5,
  rango: { minimo: 90.45, maximo: 105.53 },
};

async function montar(p = TODOS) {
  const ctl = configurar([], { banderas: { core002: true } }, [
    {
      provide: PRESENTADOR_DE_AUTORIZACION,
      useFactory: () => crearPresentador(TestBed.inject(Injector)),
    },
  ]);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(PreciosDeSucursal);
  f.detectChanges();
  ctl.expectOne(`${API}/cat/listas-precio?pagina=1&tamano=200`).flush(pagina([LISTA]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montado = Awaited<ReturnType<typeof montar>>;

async function conLista(m: Montado, precios: PrecioDeSucursal[]) {
  (m.f.componentInstance as unknown as { cambiarLista(v: string): void }).cambiarLista('lista-a');
  await asentar(m.f);
  m.ctl.expectOne(`${PS}?pagina=1&tamano=50&listaPrecioId=lista-a`).flush(pagina(precios));
  await asentar(m.f);
}

/** Abre el panel y llena lo mínimo para guardar. */
async function llenar(m: Montado, importe = '97.25') {
  boton(m.el, 'Nuevo precio de sucursal')?.click();
  await asentar(m.f);
  const form = ng(panel().querySelector('app-precio-sucursal-formulario') as Element);
  form['conceptoId'].set('conc-1');
  form['listaPrecioId'].set('lista-a');
  escribir(campoPorEtiqueta(panel(), 'Importe'), importe);
  escribir(campoPorEtiqueta(panel(), 'Motivo'), 'precio de la plaza');
  await asentar(m.f);
}

async function guardar(m: Montado) {
  (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
  await asentar(m.f);
}

describe('estadoDePrecioDeSucursal (IT-600)', () => {
  it('distingue vigente, programado, cerrado y cancelado (por estado o bandera)', () => {
    const ahora = new Date();
    expect(estadoDePrecioDeSucursal(VIGENTE, ahora)).toBe('vigente');
    expect(estadoDePrecioDeSucursal(PROGRAMADO, ahora)).toBe('programado');
    expect(estadoDePrecioDeSucursal({ ...VIGENTE, vigenteHasta: pasado }, ahora)).toBe('cerrado');
    expect(estadoDePrecioDeSucursal(CANCELADO, ahora)).toBe('cancelado');
    expect(estadoDePrecioDeSucursal({ ...PROGRAMADO, estado: 'cancelado' }, ahora)).toBe(
      'cancelado',
    );
  });
});

describe('Precios de sucursal (IT-600; SPEC-CAT-002 §5, §7 a §9)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('sin lista ni concepto no consulta y lo dice', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Elige una lista o un concepto');
    m.ctl.expectNone((r) => r.url === PS);
  });

  it('historial con estado; solo el programado ofrece cancelar; sin costo ni edición', async () => {
    const m = await montar();
    await conLista(m, [PROGRAMADO, VIGENTE, CANCELADO]);
    expect(m.el.textContent).toContain('FIC-001');
    expect(m.el.textContent).toContain('Programado');
    expect(m.el.textContent).toContain('Vigente');
    expect(m.el.textContent).toContain('Cancelado');
    expect(m.el.querySelectorAll('[data-cancelar]')).toHaveLength(1);
    expect(boton(m.el, 'Editar')).toBeNull();
    expect(m.el.textContent?.toLowerCase()).not.toContain('costo');
  });

  it('un error al listar se dice como error, no como «no hay precios»', async () => {
    const m = await montar();
    (m.f.componentInstance as unknown as { cambiarLista(v: string): void }).cambiarLista('lista-a');
    await asentar(m.f);
    m.ctl
      .expectOne(`${PS}?pagina=1&tamano=50&listaPrecioId=lista-a`)
      .flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('No hay precios de sucursal');
  });

  it('sin cat.precio_sucursal.administrar no hay «Nuevo precio de sucursal» ni «Cancelar»', async () => {
    const m = await montar(['cat.precio.consultar', 'cat.precio.administrar']);
    await conLista(m, [PROGRAMADO]);
    expect(boton(m.el, 'Nuevo precio de sucursal')).toBeNull();
    expect(m.el.querySelector('[data-cancelar]')).toBeNull();
  });

  it('con cat.precio_sucursal.administrar sí se ofrecen las dos', async () => {
    const m = await montar();
    await conLista(m, [PROGRAMADO]);
    expect(boton(m.el, 'Nuevo precio de sucursal')).not.toBeNull();
    expect(m.el.querySelector('[data-cancelar]')).not.toBeNull();
  });

  it('cancelar el programado: POST /cancelar con motivo, Idempotency-Key y relectura', async () => {
    const m = await montar();
    await conLista(m, [PROGRAMADO]);
    (m.el.querySelector('[data-cancelar]') as HTMLElement).click();
    await asentar(m.f);
    const d = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(d, 'Motivo'), 'fecha errónea');
    await asentar(m.f);
    boton(d, 'Cancelar precio')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${PS}/ps-2/cancelar`);
    expect(q.request.body).toEqual({ motivo: 'fecha errónea' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(CANCELADO);
    await asentar(m.f);
    m.ctl.expectOne(`${PS}?pagina=1&tamano=50&listaPrecioId=lista-a`).flush(pagina([CANCELADO]));
  });

  it('alta: cuerpo exacto SIN sucursalId; muestra precio de empresa, rango y advertencias; relee al cerrar', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m);
    await guardar(m);
    const q = m.ctl.expectOne(PS);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      conceptoId: 'conc-1',
      listaPrecioId: 'lista-a',
      importe: 97.25,
      motivo: 'precio de la plaza',
    });
    expect('sucursalId' in q.request.body).toBe(false);
    q.flush({
      ...RESPUESTA,
      advertencias: [{ codigo: 'cat.precio.bajo_margen', mensaje: 'Queda bajo el margen mínimo.' }],
    });
    await asentar(m.f);
    expect(panel().querySelector('[data-precio-empresa]')?.textContent).toContain('100.50');
    expect(panel().querySelector('[data-rango]')?.textContent).toContain('90.45');
    expect(panel().querySelector('[data-rango]')?.textContent).toContain('105.53');
    expect(panel().querySelector('[data-advertencia]')?.textContent).toContain('margen mínimo');
    expect(await violacionesAxe(capa())).toEqual([]);
    boton(panel(), 'Listo')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${PS}?pagina=1&tamano=50&listaPrecioId=lista-a`).flush(pagina([VIGENTE]));
  });

  it('valida en su campo: motivo obligatorio y «1,5» no es un importe', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m, '1,5');
    escribir(campoPorEtiqueta(panel(), 'Motivo'), '');
    await asentar(m.f);
    await guardar(m);
    expect(panel().textContent).toContain('punto decimal');
    expect(panel().textContent).toContain('Escribe el motivo');
    m.ctl.expectNone(PS);
  });

  it('BR-CAT-003 AC-V2-02: fuera_de_politica muestra el mínimo y el máximo del cuerpo', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m, '106.37');
    await guardar(m);
    m.ctl.expectOne(PS).flush(
      {
        codigo: 'cat.precio_sucursal.fuera_de_politica',
        rango: { minimo: 90.12, maximo: 105.07 },
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    const t = panel().querySelector('[data-error]')?.textContent ?? '';
    expect(t).toContain('rango');
    expect(t).toContain('90.12');
    expect(t).toContain('105.07');
  });

  it('BR-CAT-003 AC-V2-01: sin_politica se explica en español', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m);
    await guardar(m);
    m.ctl
      .expectOne(PS)
      .flush({ codigo: 'cat.precio_sucursal.sin_politica' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('No hay política');
  });

  it('dos a la vez: 409 core.version_obsoleta pide revisar el historial', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m);
    await guardar(m);
    m.ctl
      .expectOne(PS)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('al mismo tiempo');
  });

  it('respuesta perdida de algo que sí se guardó: el reintento repite la MISMA clave y el mismo cuerpo', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m);
    await guardar(m);
    const primera = m.ctl.expectOne(PS);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.error(new ProgressEvent('error'), { status: 0, statusText: '' });
    await asentar(m.f);
    expect(panel().querySelector('[data-sin-confirmar]')).not.toBeNull();
    // Lo que se teclee ahora no cambia el envío congelado.
    escribir(campoPorEtiqueta(panel(), 'Motivo'), 'otro motivo');
    await asentar(m.f);
    await guardar(m);
    const segunda = m.ctl.expectOne(PS);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segunda.request.body).toEqual(primera.request.body);
    segunda.flush(RESPUESTA);
    await asentar(m.f);
    expect(panel().querySelector('[data-resultado]')).not.toBeNull();
  });

  it('cerrar con el envío sin respuesta pide confirmación', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m);
    await guardar(m);
    m.ctl.expectOne(PS).error(new ProgressEvent('error'), { status: 0, statusText: '' });
    await asentar(m.f);
    boton(panel(), 'Cancelar')?.click();
    await asentar(m.f);
    await esperar();
    expect(document.querySelector('.ui-dialogo')?.textContent).toContain('pudo quedar guardado');
  });

  it('CP-CAT bajo el costo: el 428 abre la autorización y reenvía con autorizacionId y la MISMA clave', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    await llenar(m, '40.15');
    await guardar(m);
    const primera = m.ctl.expectOne(PS);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.flush(
      {
        tipo: 'requiere-autorizacion',
        solicitudId: 'sol-7',
        accion: 'cat.precio.autorizar',
        motivoRequerido: false,
        valorSolicitado: 40.15,
        unidad: 'importe',
        limiteUsuario: 0,
      },
      { status: 428, statusText: 'Precondition Required' },
    );
    for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++) await esperar(5);
    await esperar(30);
    const d = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'jefe');
    escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'clave-ficticia');
    boton(d, 'Autorizar')?.click();
    await esperar();
    m.ctl
      .expectOne(`${API}/core/autorizaciones/sol-7/aprobar`)
      .flush({ id: 'sol-7', estado: 'aprobada' });
    await esperar();
    const reenvio = m.ctl.expectOne(PS);
    expect(reenvio.request.body).toEqual({ ...primera.request.body, autorizacionId: 'sol-7' });
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    reenvio.flush(RESPUESTA);
    await asentar(m.f);
    expect(panel().querySelector('[data-resultado]')).not.toBeNull();
  });

  it('axe: la lista y el panel de precio nuevo', async () => {
    const m = await montar();
    await conLista(m, [PROGRAMADO, VIGENTE]);
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Nuevo precio de sucursal')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

/** La instancia del componente de un elemento (herramienta de depuración de Angular, solo en pruebas). */
function ng(e: Element): Record<string, { set(v: unknown): void }> {
  const g = (globalThis as unknown as { ng: { getComponent(e: Element): unknown } }).ng;
  return g.getComponent(e) as Record<string, { set(v: unknown): void }>;
}

describe('IT-810: el foco vuelve a quien abrió el panel aunque la lista se relea', () => {
  afterEach(() => limpiar());
  const pulsarEsc = () =>
    (document.activeElement ?? document.body).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );

  it('IT-810 Nuevo precio desde el botón de la cabecera: con la relectura en vuelo el botón tiene el foco', async () => {
    const m = await montar();
    await conLista(m, [VIGENTE]);
    const abridor = m.el.querySelector('[data-nuevo]') as HTMLElement;
    abridor.focus();
    abridor.click();
    await asentar(m.f);
    pulsarEsc();
    await asentar(m.f);
    const relectura = m.ctl.expectOne(`${PS}?pagina=1&tamano=50&listaPrecioId=lista-a`);
    expect(abridor.isConnected).toBe(true);
    expect(document.activeElement, 'con la relectura en vuelo, el foco no está en el botón').toBe(
      abridor,
    );
    relectura.flush(pagina([VIGENTE]));
    await asentar(m.f);
    expect(document.activeElement, 'tras la relectura, el foco no está en el botón').toBe(abridor);
    m.ctl.verify();
  });
});
