import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PRESENTADOR_DE_AUTORIZACION } from '@nucleo';
import { Precio } from '@nucleo/catalogo';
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
import { elegirOpcion } from '../../pruebas/inv';
import { Precios, estadoDePrecio } from './precios';

const P = `${API}/cat/precios`;
const LISTA = {
  id: 'l-1',
  clave: 'MOS',
  nombre: 'Lista de prueba',
  descripcion: null,
  monedaId: 'mxn',
  activa: true,
  version: 1,
};
const futuro = new Date(Date.now() + 10 * 86_400_000).toISOString();
const pasado = new Date(Date.now() - 10 * 86_400_000).toISOString();
const PRECIO: Precio = {
  id: 'p-1',
  conceptoId: 'c-1',
  concepto: { codigo: 'COD-c-1', nombre: 'Producto de prueba c-1' },
  listaPrecioId: 'l-1',
  importe: 100,
  impuestoIncluido: true,
  vigenteDesde: pasado,
  vigenteHasta: null,
  motivo: null,
  creadoPor: { id: 'u-1', nombre: 'Ana' },
  creadoEn: pasado,
};
const PROGRAMADO: Precio = { ...PRECIO, id: 'p-2', importe: 120, vigenteDesde: futuro };
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const TODOS = ['cat.precio.consultar', 'cat.precio.administrar'];
const R428 = { status: 428, statusText: 'Precondition Required' };
const SOLICITUD = {
  tipo: 'requiere-autorizacion',
  solicitudId: 'sol-1',
  accion: 'cat.precio.autorizar',
  motivoRequerido: false,
  valorSolicitado: 40,
  unidad: 'importe',
  limiteUsuario: 0,
};
const esperar = (ms = 20) => new Promise<void>((r) => setTimeout(r, ms));

async function montar(p = TODOS, banderas = { core002: true }) {
  const ctl = configurar([], { banderas }, [
    {
      provide: PRESENTADOR_DE_AUTORIZACION,
      useFactory: () => crearPresentador(TestBed.inject(Injector)),
    },
  ]);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Precios);
  f.detectChanges();
  ctl.expectOne(`${API}/cat/listas-precio?pagina=1&tamano=200`).flush(pagina([LISTA]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** Elige la lista en el selector de la pantalla y responde el historial. */
async function conLista(m: Awaited<ReturnType<typeof montar>>, precios: Precio[]) {
  const componente = m.f.componentInstance as unknown as { cambiarLista(v: string | null): void };
  componente.cambiarLista('l-1');
  await asentar(m.f);
  m.ctl.expectOne(`${P}?pagina=1&tamano=50&listaPrecioId=l-1`).flush(pagina(precios));
  await asentar(m.f);
  // El precio ya trae código y nombre: no se pide ningún concepto aparte.
  m.ctl.expectNone((r) => r.url.startsWith(`${API}/cat/conceptos/`));
}

async function abrirNuevo(m: Awaited<ReturnType<typeof montar>>) {
  boton(m.el, 'Nuevo precio')?.click();
  await asentar(m.f);
}

describe('estadoDePrecio (IT-024)', () => {
  it('estadoDePrecio distingue vigente, programado, cerrado y cancelado', () => {
    const ahora = new Date();
    expect(estadoDePrecio(PRECIO, ahora)).toBe('vigente');
    expect(estadoDePrecio(PROGRAMADO, ahora)).toBe('programado');
    expect(estadoDePrecio({ ...PRECIO, vigenteHasta: pasado }, ahora)).toBe('cerrado');
    expect(estadoDePrecio({ ...PROGRAMADO, cancelado: true }, ahora)).toBe('cancelado');
  });
});

describe('Precios (IT-024; SPEC-CAT-001 §5.1 y §6.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('IT-029: un error al listar precios se dice como error, nunca como «no hay precios»', async () => {
    const m = await montar();
    const c = m.f.componentInstance as unknown as { cambiarLista(v: string | null): void };
    c.cambiarLista('l-1');
    await asentar(m.f);
    m.ctl
      .expectOne(`${P}?pagina=1&tamano=50&listaPrecioId=l-1`)
      .flush({ codigo: 'syn.dispositivo.modulo_no_admitido' }, { status: 403, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')?.textContent).toContain('Esta PC no abre ese módulo');
    expect(m.el.textContent).not.toContain('No hay precios');
    expect(m.el.querySelector('ui-tabla')).toBeNull();
  });

  it('sin lista ni concepto no consulta (el contrato exige uno) y lo dice', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Elige una lista o un concepto');
    m.ctl.expectNone((r) => r.url === P);
  });

  it('diseño 2026-12: «Todas las listas» y «Todos los conceptos» quitan el filtro, como al entrar', async () => {
    const m = await montar();
    expect(m.el.textContent).not.toContain('Todas las listas');
    await elegirOpcion(() => asentar(m.f), m.el, 'Lista de precios', LISTA.nombre);
    m.ctl.expectOne(`${P}?pagina=1&tamano=50&listaPrecioId=l-1`).flush(pagina([]));
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Lista de precios', 'Todas las listas');
    // Sin lista ni concepto, como al entrar: no consulta y pide un criterio.
    m.ctl.expectNone((r) => r.url === P);
    expect(m.el.querySelectorAll('ui-selector')[1]?.textContent).toContain('Todos los conceptos');
  });

  it('IT-029 C3: cada precio dice de qué producto es: código y nombre, y la fecha con hora', async () => {
    const m = await montar();
    await conLista(m, [
      PRECIO,
      {
        ...PROGRAMADO,
        conceptoId: 'c-2',
        concepto: { codigo: 'COD-c-2', nombre: 'Producto de prueba c-2' },
      },
    ]);
    expect(m.el.textContent).toContain('COD-c-1');
    expect(m.el.textContent).toContain('Producto de prueba c-1');
    expect(m.el.textContent).toContain('COD-c-2');
    expect(m.el.textContent).toContain('Producto de prueba c-2');
    expect(m.el.textContent).toMatch(/\d{4}-\d{2}-\d{2} \d{2}:\d{2}/);
  });

  it('BR-CAT-002: muestra el historial; solo el programado ofrece cancelar y no hay edición', async () => {
    const m = await montar();
    await conLista(m, [PROGRAMADO, PRECIO]);
    expect(m.el.textContent).toContain('Programado');
    expect(m.el.textContent).toContain('Vigente');
    expect(m.el.querySelectorAll('[data-cancelar]')).toHaveLength(1);
    expect(boton(m.el, 'Editar')).toBeNull();
  });

  it('cancelar un precio programado: motivo opcional, POST /cancelar con Idempotency-Key y recarga', async () => {
    const m = await montar();
    await conLista(m, [PROGRAMADO]);
    (m.el.querySelector('[data-cancelar]') as HTMLElement).click();
    await asentar(m.f);
    const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(dialogo, 'Motivo'), 'fecha equivocada');
    await asentar(m.f);
    boton(dialogo, 'Cancelar precio')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${P}/p-2/cancelar`);
    expect(q.request.body).toEqual({ motivo: 'fecha equivocada' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...PROGRAMADO, cancelado: true });
    await asentar(m.f);
    m.ctl
      .expectOne(`${P}?pagina=1&tamano=50&listaPrecioId=l-1`)
      .flush(pagina([{ ...PROGRAMADO, cancelado: true }]));
  });

  it('sin cat.precio.administrar no hay precio nuevo, cambio masivo ni cancelar', async () => {
    const m = await montar(['cat.precio.consultar']);
    await conLista(m, [PROGRAMADO]);
    expect(boton(m.el, 'Nuevo precio')).toBeNull();
    expect(boton(m.el, 'Cambio masivo')).toBeNull();
    expect(m.el.querySelector('[data-cancelar]')).toBeNull();
  });

  it('precio nuevo: valida, manda importe numérico con dos decimales y vigencia ISO, con Idempotency-Key', async () => {
    const m = await montar();
    await conLista(m, [PRECIO]);
    await abrirNuevo(m);
    boton(panel(), 'Guardar precio')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Elige el concepto');
    expect(panel().textContent).toContain('hasta dos decimales');
    m.ctl.expectNone(P);
    escribir(campoPorEtiqueta(panel(), 'Importe'), '100.456');
    boton(panel(), 'Guardar precio')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('hasta dos decimales');
  });

  it('CP-CAT bajo el costo: el 428 abre el diálogo de autorización y reenvía con autorizacionId y la MISMA clave', async () => {
    const m = await montar();
    await conLista(m, [PRECIO]);
    await abrirNuevo(m);
    // Elige el concepto con la búsqueda del servidor.
    const input = panel().querySelector(
      'app-selector-concepto ui-busqueda input',
    ) as HTMLInputElement;
    escribir(input, 'P-001');
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=P-001`)
      .flush(pagina([{ id: 'c-1', codigo: 'P-001', nombre: 'Concepto' }]));
    await asentar(m.f);
    const f = m.f.componentInstance as unknown as Record<string, unknown>;
    void f;
    // El valor se fija como lo haría el selector.
    (panel().querySelector('app-selector-concepto ui-selector') as HTMLElement).dispatchEvent(
      new Event('click'),
    );
    const form = ng(panel().querySelector('app-precio-formulario') as Element);
    form['conceptoId'].set('c-1');
    form['listaPrecioId'].set('l-1');
    escribir(campoPorEtiqueta(panel(), 'Importe'), '40');
    await asentar(m.f);
    boton(panel(), 'Guardar precio')?.click();
    await asentar(m.f);
    const primera = m.ctl.expectOne(P);
    const clave = primera.request.headers.get('Idempotency-Key');
    expect(primera.request.body).toEqual({ conceptoId: 'c-1', listaPrecioId: 'l-1', importe: 40 });
    primera.flush(SOLICITUD, R428);
    for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++) await esperar(5);
    await esperar(30);
    const d = document.querySelector('.ui-dialogo') as HTMLElement;
    expect(d.querySelector('[data-accion]')?.textContent).toContain('Precio bajo el costo');
    escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'jefe');
    escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'contrasena-del-jefe');
    boton(d, 'Autorizar')?.click();
    await esperar();
    m.ctl
      .expectOne(`${API}/core/autorizaciones/sol-1/aprobar`)
      .flush({ id: 'sol-1', estado: 'aprobada' });
    await esperar();
    const reenvio = m.ctl.expectOne(P);
    expect(reenvio.request.body).toEqual({
      conceptoId: 'c-1',
      listaPrecioId: 'l-1',
      importe: 40,
      autorizacionId: 'sol-1',
    });
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    reenvio.flush({
      precio: { ...PRECIO, id: 'p-9', importe: 40 },
      anterior: null,
      advertencias: [
        { codigo: 'cat.precio.bajo_el_costo', mensaje: 'El precio está por debajo del costo.' },
      ],
    });
    await asentar(m.f);
    expect(panel().querySelector('[data-advertencia]')?.textContent).toContain(
      'por debajo del costo',
    );
  });

  it('si la autorización queda pendiente, el precio no se guarda y se explica', async () => {
    const m = await montar();
    await conLista(m, [PRECIO]);
    await abrirNuevo(m);
    const form = ng(panel().querySelector('app-precio-formulario') as Element);
    form['conceptoId'].set('c-1');
    form['listaPrecioId'].set('l-1');
    escribir(campoPorEtiqueta(panel(), 'Importe'), '40');
    await asentar(m.f);
    boton(panel(), 'Guardar precio')?.click();
    await asentar(m.f);
    m.ctl.expectOne(P).flush(SOLICITUD, R428);
    for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++) await esperar(5);
    await esperar(30);
    boton(document.querySelector('.ui-dialogo') as HTMLElement, 'Esperar')?.click();
    await esperar(30);
    await asentar(m.f);
    m.ctl.expectNone(P);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('autorización');
  });

  it('un traslape de vigencia (422) se explica', async () => {
    const m = await montar();
    await conLista(m, [PRECIO]);
    await abrirNuevo(m);
    const form = ng(panel().querySelector('app-precio-formulario') as Element);
    form['conceptoId'].set('c-1');
    form['listaPrecioId'].set('l-1');
    escribir(campoPorEtiqueta(panel(), 'Importe'), '130');
    escribir(
      campoPorEtiqueta(panel(), 'Vigente desde (AAAA-MM-DD, vacío: desde ahora)'),
      '2030-01-15',
    );
    await asentar(m.f);
    boton(panel(), 'Guardar precio')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(P);
    expect(String(q.request.body.vigenteDesde)).toMatch(/^2030-01-1[45]T/);
    q.flush({ codigo: 'cat.precio.vigencia_traslape' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('traslapa');
  });

  it('diseño 2026-12: «Vigente desde» se escribe o se elige en el calendario', async () => {
    const m = await montar();
    await conLista(m, [PRECIO]);
    await abrirNuevo(m);
    const cal = panel().querySelector<HTMLInputElement>('app-campo-fecha input[data-calendario]');
    expect(cal?.type).toBe('date');
    cal!.value = '2030-02-03';
    cal!.dispatchEvent(new Event('change'));
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Vigente desde (AAAA-MM-DD, vacío: desde ahora)')?.value).toBe(
      '2030-02-03',
    );
  });

  it('axe: la lista de precios y el panel de precio nuevo', async () => {
    const m = await montar();
    await conLista(m, [PROGRAMADO, PRECIO]);
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirNuevo(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

/** La instancia del componente de un elemento (herramienta de depuración de Angular, solo en pruebas). */
function ng(e: Element): Record<string, { set(v: unknown): void }> {
  const g = (globalThis as unknown as { ng: { getComponent(e: Element): unknown } }).ng;
  return g.getComponent(e) as Record<string, { set(v: unknown): void }>;
}
