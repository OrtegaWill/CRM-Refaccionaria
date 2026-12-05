import { TestBed } from '@angular/core/testing';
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
  elegirOpcion,
  responderAlmacenes,
  responderMotivos,
} from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ConceptosDeInv } from './conceptos.servicio';
import { Ajustes } from './ajustes';

const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement | null;
const enviar = () => panel().querySelector('button[type="submit"]') as HTMLButtonElement;

describe('Solicitud de ajuste sin respuesta (IT-162, H2; SPEC-INV-002 §5.1, FR-INV-010)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function preparar(clics = 1, fallaEtiqueta = false) {
    const ctl = configurar();
    await conSesion(
      ctl,
      permisos('inv.ajuste.solicitar', 'inv.existencia.consultar', 'cat.producto.consultar'),
    );
    const f = TestBed.createComponent(Ajustes);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(`${INV}/ajustes?pagina=1&tamano=50`).flush(pagina([]));
    const esperar = () => asentar(f);
    await esperar();
    boton(f.nativeElement, 'Solicitar ajuste')?.click();
    await esperar();
    responderMotivos(ctl);
    await esperar();
    await elegirOpcion(esperar, panel(), 'Almacén', 'AL1');
    await elegirOpcion(esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), 'COD');
    await new Promise((r) => setTimeout(r, 400));
    await esperar();
    ctl.expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`).flush(pagina([CONCEPTO_A], 20));
    await esperar();
    await elegirOpcion(
      esperar,
      panel().querySelector('app-selector-concepto') as HTMLElement,
      'Producto',
      'COD-001',
    );
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
    if (fallaEtiqueta) {
      // IT-324: la búsqueda del producto falla y no debe dejar la línea bloqueada.
      vi.spyOn(TestBed.inject(ConceptosDeInv), 'etiqueta').mockRejectedValueOnce(
        new Error('falla'),
      );
    }
    for (let i = 0; i < clics; i++) boton(panel(), 'Agregar línea')?.click();
    await esperar();
    if (clics > 1) {
      // C1: mientras entra la línea no se puede solicitar sin ella.
      expect(enviar().disabled).toBe(true);
    }
    if (fallaEtiqueta) return { ctl, esperar };
    ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await esperar();
    return { ctl, esperar };
  }

  async function enviado(clics = 1) {
    const m = await preparar(clics);
    enviar().click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/ajustes`);
    return { ctl: m.ctl, esperar: m.esperar, q };
  }

  it('IT-324: si buscar el producto falla, la línea no queda bloqueada y se dice el error', async () => {
    await preparar(1, true);
    expect(panel().querySelector('[aria-busy="true"]')).toBeNull();
    expect(boton(panel(), 'Agregar línea')?.hasAttribute('disabled') ?? false).toBe(false);
    expect(panel().textContent).toContain('No se pudo agregar el producto');
  });

  it('el envío queda congelado: reintentar repite el mismo cuerpo y la misma clave, aunque se edite', async () => {
    const m = await enviado();
    m.q.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(enviar().disabled).toBe(true);
    escribir(campoPorEtiqueta(panel(), 'Observaciones'), 'cambio posterior');
    panel()
      .querySelector('form')
      ?.dispatchEvent(new Event('submit', { cancelable: true }));
    await m.esperar();
    m.ctl.expectNone(`${INV}/ajustes`);
    expect(boton(panel(), 'Quitar')?.hasAttribute('disabled') ?? true).toBe(true);
    (panel().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await m.esperar();
    const r = m.ctl.expectOne(`${INV}/ajustes`);
    expect(r.request.body).toEqual(m.q.request.body);
    expect(r.request.headers.get('Idempotency-Key')).toBe(
      m.q.request.headers.get('Idempotency-Key'),
    );
  });

  it('C1: pulsar «Agregar línea» dos veces mientras entra agrega una sola línea', async () => {
    const m = await enviado(2);
    expect((m.q.request.body as { lineas: unknown[] }).lineas).toHaveLength(1);
    expect((m.q.request.body as { lineas: { cantidad: number }[] }).lineas[0].cantidad).toBe(2);
    expect(panel().querySelectorAll('[data-linea]')).toHaveLength(1);
  });

  it('un rechazo definitivo no congela: se puede corregir y enviar de nuevo', async () => {
    const m = await enviado();
    m.q.flush({ codigo: 'x' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).toBeNull();
    expect(enviar().disabled).toBe(false);
  });

  it('mientras se envía no se cierra; sin respuesta, cerrar avisa que puede haber quedado registrada', async () => {
    const m = await enviado();
    boton(panel(), 'Cancelar')?.click();
    await m.esperar();
    expect(panel()).not.toBeNull();
    expect(dialogo()).toBeNull();
    m.q.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Cancelar')?.click();
    await m.esperar();
    expect(dialogo()?.textContent).toContain('puede haber quedado registrada');
    expect(capa()).not.toBeNull();
  });
});

describe('IT-330, K1: Enter no solicita el ajuste a medio capturar', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  const entrar = (e: Element | null) => {
    const ev = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
    (e as Element).dispatchEvent(ev);
    return ev;
  };
  const otro = { ...CONCEPTO_A, id: 'c-2', codigo: 'COD-002' };

  async function conSegundoElegido() {
    const ctl = configurar();
    await conSesion(
      ctl,
      permisos('inv.ajuste.solicitar', 'inv.existencia.consultar', 'cat.producto.consultar'),
    );
    const f = TestBed.createComponent(Ajustes);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(`${INV}/ajustes?pagina=1&tamano=50`).flush(pagina([]));
    const esperar = () => asentar(f);
    await esperar();
    boton(f.nativeElement, 'Solicitar ajuste')?.click();
    await esperar();
    responderMotivos(ctl);
    await esperar();
    await elegirOpcion(esperar, panel(), 'Almacén', 'AL1');
    await elegirOpcion(esperar, panel(), 'Motivo', 'Motivo de prueba uno');
    for (const [concepto, q] of [
      [CONCEPTO_A, 'COD'],
      [otro, 'DOS'],
    ] as const) {
      escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), q);
      await new Promise((r) => setTimeout(r, 400));
      await esperar();
      ctl.expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=${q}`).flush(pagina([concepto], 20));
      await esperar();
      await elegirOpcion(
        esperar,
        panel().querySelector('app-selector-concepto') as HTMLElement,
        'Producto',
        concepto.codigo,
      );
      escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
      if (concepto === otro) break;
      boton(panel(), 'Agregar línea')?.click();
      await esperar();
      ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
      await esperar();
    }
    return { ctl, esperar };
  }

  it('Enter en «Cantidad» agrega la línea y no solicita', async () => {
    const m = await conSegundoElegido();
    expect(entrar(campoPorEtiqueta(panel(), 'Cantidad')).defaultPrevented).toBe(true);
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-2`).flush(otro);
    await m.esperar();
    expect(panel().querySelectorAll('[data-linea]')).toHaveLength(2);
    m.ctl.expectNone(`${INV}/ajustes`);
  });

  it('Enter en la cabecera no envía; con un producto sin agregar no se solicita y se puede quitar', async () => {
    const m = await conSegundoElegido();
    expect(entrar(campoPorEtiqueta(panel(), 'Observaciones')).defaultPrevented).toBe(true);
    enviar().click();
    await m.esperar();
    m.ctl.expectNone(`${INV}/ajustes`);
    expect(panel().querySelector('[data-error-lineas]')?.textContent).toContain('sin agregar');
    (panel().querySelector('[data-descartar-producto]') as HTMLButtonElement).click();
    await m.esperar();
    enviar().click();
    await m.esperar();
    m.ctl.expectOne(`${INV}/ajustes`);
  });
});
