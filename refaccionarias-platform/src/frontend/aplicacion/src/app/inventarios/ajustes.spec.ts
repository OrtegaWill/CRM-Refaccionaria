import { TestBed } from '@angular/core/testing';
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
import {
  CONCEPTO_A,
  INV,
  atender428,
  configurarInv,
  solicitud428,
  MOTIVO_A,
  elegirOpcion,
  responderAlmacenes,
  responderMotivos,
} from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Ajustes } from './ajustes';

const UUID_V7 = /^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;
const URL = `${INV}/ajustes?pagina=1&tamano=50`;
const AJUSTE = {
  id: 'aj-1',
  folio: 'AJ-0001',
  clase: 'ajuste',
  almacenId: 'al-1',
  motivoId: 'mo-1',
  observaciones: 'Observación de prueba',
  estado: 'solicitado',
  conteoId: null,
  traspasoId: null,
  solicitadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  solicitadoEn: '2026-12-01T10:00:00-06:00',
  autorizadoPor: null,
  autorizadoEn: null,
  autoautorizada: false,
  lineas: [
    {
      id: 'jl-1',
      conceptoId: 'c-1',
      codigo: 'COD-001',
      nombre: 'Concepto de prueba uno',
      sentido: -1,
      cantidad: 2,
      costoUnitario: 9.5,
      movimientoId: null,
    },
  ],
  version: 5,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const SOLICITA = ['inv.ajuste.solicitar', 'inv.existencia.consultar', 'cat.producto.consultar'];

async function montar(
  p = [...SOLICITA, 'inv.ajuste.autorizar'],
  filas: object[] = [AJUSTE],
  con428 = false,
) {
  const ctl = configurarInv(con428);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Ajustes);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.some((x) => x.startsWith('inv.ajuste'))) ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  const esperar = () => asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

/** Busca un producto, lo elige y responde la lectura de su etiqueta. */
async function elegirProducto(m: Awaited<ReturnType<typeof montar>>) {
  escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), 'COD');
  await new Promise((r) => setTimeout(r, 400));
  await m.esperar();
  m.ctl.expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`).flush(pagina([CONCEPTO_A], 20));
  await m.esperar();
  await elegirOpcion(
    m.esperar,
    panel().querySelector('app-selector-concepto') as HTMLElement,
    'Producto',
    'COD-001',
  );
}

async function abrirFormulario(m: Awaited<ReturnType<typeof montar>>) {
  boton(m.el, 'Solicitar ajuste')?.click();
  await m.esperar();
  responderMotivos(m.ctl);
  await m.esperar();
}

describe('Ajustes y mermas (IT-030; SPEC-INV-002 §5.1, FR-INV-010)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista folio, clase, estado y quién lo solicitó', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('AJ-0001');
    expect(t).toContain('Solicitado');
    expect(t).toContain('Usuaria de prueba');
  });

  it('solicitar sin motivos configurados lo dice y no deja guardar', async () => {
    const m = await montar();
    boton(m.el, 'Solicitar ajuste')?.click();
    await m.esperar();
    responderMotivos(m.ctl, []);
    await m.esperar();
    expect(panel().querySelector('[data-sin-motivos]')?.textContent).toContain(
      'Todavía no hay motivos',
    );
    expect((panel().querySelector('button[type="submit"]') as HTMLButtonElement).disabled).toBe(
      true,
    );
  });

  it('solicitar sin datos dice qué falta y no envía nada', async () => {
    const m = await montar();
    await abrirFormulario(m);
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await m.esperar();
    const t = panel().textContent ?? '';
    expect(t).toContain('Elige el almacén');
    expect(t).toContain('Elige un motivo');
    expect(t).toContain('Agrega al menos una línea');
    m.ctl.expectNone(`${INV}/ajustes`);
  });

  it('una merma solo admite salidas y manda el cuerpo exacto con Idempotency-Key', async () => {
    const m = await montar();
    await abrirFormulario(m);
    await elegirOpcion(m.esperar, panel(), 'Clase', 'Merma');
    expect(panel().textContent).not.toContain('Sentido');
    await elegirOpcion(m.esperar, panel(), 'Almacén', 'AL1');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    await elegirProducto(m);
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
    boton(panel(), 'Agregar línea')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
    expect(panel().querySelector('[data-linea]')?.textContent).toContain(
      'COD-001 · Concepto de prueba uno',
    );
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/ajustes`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      ajusteId: expect.stringMatching(UUID_V7),
      clase: 'merma',
      almacenId: 'al-1',
      motivoId: MOTIVO_A.id,
      lineas: [{ conceptoId: 'c-1', sentido: -1, cantidad: 2 }],
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('criterio 3: sin cat.costo.consultar no se pide ni se manda el costo de una entrada', async () => {
    const m = await montar();
    await abrirFormulario(m);
    await elegirOpcion(m.esperar, panel(), 'Sentido', 'Entrada');
    expect(panel().textContent).not.toContain('Costo unitario');
  });

  it('criterio 3: con cat.costo.consultar el costo de una entrada es opcional y viaja con la línea', async () => {
    const m = await montar([...SOLICITA, 'cat.costo.consultar']);
    await abrirFormulario(m);
    await elegirOpcion(m.esperar, panel(), 'Sentido', 'Entrada');
    await elegirOpcion(m.esperar, panel(), 'Almacén', 'AL1');
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    await elegirProducto(m);
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '3');
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), '4.5');
    boton(panel(), 'Agregar línea')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/ajustes`).request.body).toEqual({
      ajusteId: expect.stringMatching(UUID_V7),
      clase: 'ajuste',
      almacenId: 'al-1',
      motivoId: MOTIVO_A.id,
      lineas: [{ conceptoId: 'c-1', sentido: 1, cantidad: 3, costoUnitario: 4.5 }],
    });
  });

  it('detalle: sin costo no se ve; autorizar manda motivo opcional y version', async () => {
    const m = await montar();
    boton(m.el, 'Ver ajuste AJ-0001')?.click();
    await m.esperar();
    m.ctl.expectOne(`${INV}/ajustes/aj-1`).flush(AJUSTE);
    responderMotivos(m.ctl);
    await m.esperar();
    expect(panel().textContent).toContain('Motivo de prueba uno');
    expect(panel().textContent).not.toContain('Costo unitario');
    expect(panel().textContent).not.toContain('9.5');
    (panel().querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await m.esperar();
    boton(capa(), 'Autorizar ajuste')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/ajustes/aj-1/autorizar`);
    expect(q.request.body).toEqual({ version: 5 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(
      { codigo: 'inv.ajuste.autoautorizacion_no_permitida' },
      { status: 422, statusText: 'x' },
    );
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Quien solicitó el ajuste no puede autorizarlo',
    );
  });

  it('428 por límite de autorización: abre la autorización en la misma terminal y reenvía con autorizacionId y la MISMA clave', async () => {
    const m = await montar(undefined, [AJUSTE], true);
    boton(m.el, 'Ver ajuste AJ-0001')?.click();
    await m.esperar();
    m.ctl.expectOne(`${INV}/ajustes/aj-1`).flush(AJUSTE);
    responderMotivos(m.ctl);
    await m.esperar();
    (panel().querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await m.esperar();
    boton(capa(), 'Autorizar ajuste')?.click();
    await m.esperar();
    const r = await atender428(
      m.ctl,
      `${INV}/ajustes/aj-1/autorizar`,
      solicitud428('inv.ajuste.autorizar', 2),
    );
    expect(r.reenvio.request.body).toEqual({ version: 5, autorizacionId: 'sol-1' });
    expect(r.reenvio.request.headers.get('Idempotency-Key')).toBe(r.clave);
    r.reenvio.flush({ ...AJUSTE, estado: 'autorizado', version: 6 });
    await m.esperar();
    expect(panel()).toBeNull();
    m.ctl.expectOne(URL).flush(pagina([AJUSTE]));
  });

  it('detalle con permiso de costo muestra el costo unitario; rechazar pide motivo', async () => {
    const m = await montar([...SOLICITA, 'inv.ajuste.autorizar', 'cat.costo.consultar']);
    boton(m.el, 'Ver ajuste AJ-0001')?.click();
    await m.esperar();
    m.ctl.expectOne(`${INV}/ajustes/aj-1`).flush(AJUSTE);
    responderMotivos(m.ctl);
    await m.esperar();
    expect(panel().textContent).toContain('9.5000');
    (panel().querySelector('[data-rechazar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'no procede');
    await m.esperar();
    boton(capa(), 'Rechazar ajuste')?.click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/ajustes/aj-1/rechazar`).request.body).toEqual({
      motivo: 'no procede',
      version: 5,
    });
  });

  it('quien solo solicita no autoriza; quien solo autoriza no solicita; sin ninguno no se pide nada', async () => {
    const a = await montar(['inv.ajuste.solicitar']);
    boton(a.el, 'Ver ajuste AJ-0001')?.click();
    await a.esperar();
    a.ctl.expectOne(`${INV}/ajustes/aj-1`).flush(AJUSTE);
    responderMotivos(a.ctl);
    await a.esperar();
    expect(panel().querySelector('[data-autorizar]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar(['inv.ajuste.autorizar']);
    expect(b.el.querySelector('[data-nuevo]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const c = await montar(['inv.existencia.consultar']);
    expect(c.el.textContent).toContain('No tienes permiso');
    c.ctl.expectNone((r) => r.url.startsWith(`${INV}/ajustes`));
  });

  it('un error al listar se dice como error', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.ajuste.solicitar'));
    const f = TestBed.createComponent(Ajustes);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(URL).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-error]')).not.toBeNull();
  });

  it('revisión 1: la cantidad con coma no se acepta en el ajuste ni su costo', async () => {
    const m = await montar([...SOLICITA, 'cat.costo.consultar']);
    await abrirFormulario(m);
    await elegirOpcion(m.esperar, panel(), 'Sentido', 'Entrada');
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '1,5');
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), '2,5');
    await elegirProducto(m);
    boton(panel(), 'Agregar línea')?.click();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal y sin separador de miles');
    expect(panel().querySelectorAll('[data-linea]').length).toBe(0);
  });

  it('revisión 4: con líneas capturadas, Esc pregunta antes de descartar', async () => {
    const m = await montar();
    await abrirFormulario(m);
    await elegirProducto(m);
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
    boton(panel(), 'Agregar línea')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
    panel().dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await m.esperar();
    expect(document.querySelector('[role="alertdialog"]')?.textContent).toContain(
      'Hay una captura sin guardar',
    );
    expect(panel()).not.toBeNull();
  });

  it('revisión 3: un 409 al autorizar relee el ajuste y no reenvía solo', async () => {
    const m = await montar();
    boton(m.el, 'Ver ajuste AJ-0001')?.click();
    await m.esperar();
    m.ctl.expectOne(`${INV}/ajustes/aj-1`).flush(AJUSTE);
    responderMotivos(m.ctl);
    await m.esperar();
    (panel().querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await m.esperar();
    boton(capa(), 'Autorizar ajuste')?.click();
    await m.esperar();
    m.ctl
      .expectOne(`${INV}/ajustes/aj-1/autorizar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${INV}/ajustes/aj-1`).flush({ ...AJUSTE, estado: 'autorizado', version: 6 });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Otra persona ya cambió este ajuste',
    );
    expect(panel().querySelector('[data-autorizar]')).toBeNull();
    m.ctl.expectNone(`${INV}/ajustes/aj-1/autorizar`);
  });

  it('axe: lista, formulario y detalle', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirFormulario(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
