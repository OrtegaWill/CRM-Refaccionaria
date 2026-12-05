import { TestBed } from '@angular/core/testing';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CONCEPTO_A, configurarInv, elegirOpcion } from '../../pruebas/inv';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import { Compras } from './compras';
import { COM, COMPRA, PERMISOS_COM_TODOS } from './datos-de-prueba';

const URL = `${COM}/compras?pagina=1&tamano=50`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const PROVEEDOR = {
  ...ANA,
  id: 'pv-1',
  nombre: 'Proveedor de prueba',
  roles: ['proveedor'],
};

async function montar(p = PERMISOS_COM_TODOS) {
  const ctl = configurarInv();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Compras);
  f.detectChanges();
  ctl.expectOne(URL).flush(pagina([]));
  await asentar(f);
  const esperar = () => asentar(f);
  boton(f.nativeElement, 'Registrar compra')?.click();
  await esperar();
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

async function elegirProveedor(m: Awaited<ReturnType<typeof montar>>) {
  escribir(panel().querySelector('app-selector-tercero ui-busqueda input'), 'Prov');
  await esperarMs(400);
  await m.esperar();
  const q = m.ctl.expectOne((r) => r.url === `${API}/ter/terceros` && r.params.get('q') === 'Prov');
  expect(q.request.params.get('rol')).toBe('proveedor');
  expect(q.request.params.get('estado')).toBe('activo');
  q.flush(
    pagina(
      [PROVEEDOR, { ...PROVEEDOR, id: 'pv-2', nombre: 'Bloqueado', bloqueadoCompras: true }],
      20,
    ),
  );
  await m.esperar();
  await elegirOpcion(m.esperar, panel(), 'Proveedor', 'Proveedor de prueba');
}

async function capturarLinea(
  m: Awaited<ReturnType<typeof montar>>,
  concepto: typeof CONCEPTO_A,
  cantidad: string,
  costo: string,
  q = 'COD',
) {
  escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), q);
  await esperarMs(400);
  await m.esperar();
  m.ctl.expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=${q}`).flush(pagina([concepto], 20));
  await m.esperar();
  await elegirOpcion(
    m.esperar,
    panel().querySelector('app-selector-concepto') as HTMLElement,
    'Producto',
    concepto.codigo,
  );
  escribir(campoPorEtiqueta(panel(), 'Cantidad'), cantidad);
  escribir(campoPorEtiqueta(panel(), 'Costo unitario'), costo);
}

async function agregarLinea(
  m: Awaited<ReturnType<typeof montar>>,
  cantidad: string,
  costo: string,
) {
  await capturarLinea(m, CONCEPTO_A, cantidad, costo);
  boton(panel(), 'Agregar producto')?.click();
  await m.esperar();
  m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
  await m.esperar();
}

describe('Registrar compra (IT-038; SPEC-COM-001 §5.1, FR-COM-002, BR-COM-002)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  it('criterio 3: sin cat.costo.consultar no hay alta de compras: el costo es parte de la compra y no se pide', async () => {
    const ctl = configurarInv();
    await conSesion(ctl, permisos('com.compra.registrar'));
    const f = TestBed.createComponent(Compras);
    f.detectChanges();
    ctl.expectOne(URL).flush(pagina([]));
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-nuevo]')).toBeNull();
  });

  it('valida proveedor, documento y productos; no se envía incompleto', async () => {
    const m = await montar();
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const t = panel().textContent ?? '';
    expect(t).toContain('Elige el proveedor');
    expect(t).toContain('Escribe el documento del proveedor');
    expect(t).toContain('Agrega al menos un producto');
    m.ctl.expectNone(`${COM}/compras`);
  });

  it('cuerpo exacto: identificadores propios, costo sin IVA, sin empresa ni sucursal y con Idempotency-Key', async () => {
    const m = await montar();
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
    escribir(campoPorEtiqueta(panel(), 'Fecha del documento'), '2026-12-01');
    await agregarLinea(m, '10', '12.5');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras`);
    const b = q.request.body as { compraId: string; lineas: { lineaId: string }[] };
    expect(b).toEqual({
      compraId: expect.any(String),
      proveedorId: 'pv-1',
      documentoProveedor: 'F-100',
      fechaDocumento: '2026-12-01',
      lineas: [
        { lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 10, costoUnitario: 12.5 },
      ],
    });
    expect(esUuidV7(b.compraId) && esUuidV7(b.lineas[0].lineaId)).toBe(true);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(COMPRA);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('un proveedor bloqueado para compras aparece pero no se puede elegir', async () => {
    const m = await montar();
    escribir(panel().querySelector('app-selector-tercero ui-busqueda input'), 'Prov');
    await esperarMs(400);
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === `${API}/ter/terceros`)
      .flush(
        pagina([{ ...PROVEEDOR, id: 'pv-2', nombre: 'Bloqueado', bloqueadoCompras: true }], 20),
      );
    await m.esperar();
    (panel().querySelector('app-selector-tercero [role="combobox"]') as HTMLElement).click();
    await m.esperar();
    const o = capa().querySelector('[role="option"]') as HTMLElement;
    expect(o.textContent).toContain('bloqueado');
    expect(o.getAttribute('aria-disabled')).toBe('true');
  });

  it('registrar y recibir ahora: la compra y su recepción viajan juntas, con lo dañado aparte', async () => {
    const m = await montar();
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
    await agregarLinea(m, '10', '12.5');
    (
      Array.from(panel().querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Registrar y recibir'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    escribir(panel().querySelector('[data-danada-linea]'), '2');
    escribir(panel().querySelector('[data-recibida-linea]'), '8');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras`);
    const b = q.request.body as {
      lineas: { lineaId: string }[];
      recepcionInmediata: { recepcionId: string; lineas: object[] };
    };
    expect(b.recepcionInmediata).toEqual({
      recepcionId: expect.any(String),
      lineas: [
        {
          recepcionLineaId: expect.any(String),
          compraLineaId: b.lineas[0].lineaId,
          cantidadRecibida: 8,
          cantidadDanada: 2,
        },
      ],
    });
    expect(esUuidV7(b.recepcionInmediata.recepcionId)).toBe(true);
  });

  it('el documento repetido dice cuál compra es', async () => {
    const m = await montar();
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
    await agregarLinea(m, '1', '0');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras`);
    expect(
      (q.request.body as { lineas: { costoUnitario: number }[] }).lineas[0].costoUnitario,
    ).toBe(0);
    q.flush(
      { codigo: 'com.compra.documento_repetido', compraId: 'cp-9', folio: 'CP-0009' },
      { status: 422, statusText: 'x' },
    );
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('CP-0009');
  });

  it('criterio 2: respuesta perdida de una compra con recepción inmediata: mismo envío, misma clave; nada se edita', async () => {
    const m = await montar();
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
    await agregarLinea(m, '10', '12.5');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${COM}/compras`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((panel().querySelector('[data-registrar]') as HTMLButtonElement).disabled).toBe(true);
    expect(campoPorEtiqueta(panel(), 'Documento del proveedor')?.disabled).toBe(true);
    boton(panel(), 'Reintentar con los mismos datos')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${COM}/compras`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    q2.flush(COMPRA);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('una cantidad con coma no se acepta al agregar un producto', async () => {
    const m = await montar();
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '1,5');
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), '2,5');
    boton(panel(), 'Agregar producto')?.click();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
  });

  it('C1: doble «Agregar» sin la etiqueta en memoria deja una sola línea; mientras tanto no se registra', async () => {
    const m = await montar();
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
    await agregarLinea(m, '1', '2');
    const otro = { ...CONCEPTO_A, id: 'c-2', codigo: 'COD-002' };
    await capturarLinea(m, otro, '3', '4', 'COD-002');
    const agregar = panel().querySelector('[data-agregar-linea]') as HTMLButtonElement;
    const registrar = panel().querySelector('[data-registrar]') as HTMLButtonElement;
    agregar.click();
    agregar.click();
    await m.esperar();
    expect(agregar.disabled).toBe(true);
    expect(registrar.disabled).toBe(true);
    // Enter en un campo envía el formulario sin pasar por el botón.
    panel()
      .querySelector('form')
      ?.dispatchEvent(new Event('submit', { cancelable: true }));
    await m.esperar();
    m.ctl.expectNone(`${COM}/compras`);
    const pedidas = m.ctl.match(`${API}/cat/conceptos/c-2`);
    expect(pedidas.length).toBe(1);
    pedidas[0].flush(otro);
    await m.esperar();
    expect(panel().querySelectorAll('[data-linea]').length).toBe(2);
    expect(agregar.disabled).toBe(false);
    expect(registrar.disabled).toBe(false);
  });

  it('C2: «ya estaba registrada» sin poder leer la compra: avisa que quedó registrada y cierra', async () => {
    const m = await montar();
    const aviso = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
    await agregarLinea(m, '1', '2');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${COM}/compras`);
    const { compraId } = q.request.body as { compraId: string };
    q.flush({ codigo: 'com.compra.ya_registrada' }, { status: 409, statusText: 'Conflict' });
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras/${compraId}`).error(new ProgressEvent('error'));
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    expect(aviso).toHaveBeenCalledWith('La compra quedó registrada');
  });

  it('axe: el formulario', async () => {
    await montar();
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

const entrar = (e: Element | null) => {
  const ev = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
  (e as Element).dispatchEvent(ev);
  return ev;
};

describe('IT-330, K1: Enter no registra la compra a medio capturar', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function conUnaLinea() {
    const m = await montar();
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Documento del proveedor'), 'F-100');
    await agregarLinea(m, '10', '12.5');
    return m;
  }
  const otro = { ...CONCEPTO_A, id: 'c-2', codigo: 'COD-002' };

  for (const campo of ['Cantidad', 'Costo unitario']) {
    it(`Enter en «${campo}» agrega la línea y no registra`, async () => {
      const m = await conUnaLinea();
      await capturarLinea(m, otro, '2', '3', 'DOS');
      expect(entrar(campoPorEtiqueta(panel(), campo)).defaultPrevented).toBe(true);
      await m.esperar();
      m.ctl.expectOne(`${API}/cat/conceptos/c-2`).flush(otro);
      await m.esperar();
      expect(panel().querySelectorAll('[data-linea]')).toHaveLength(2);
      m.ctl.expectNone(`${COM}/compras`);
    });
  }

  it('Enter en la cabecera y en las cantidades de la tabla no envía el formulario', async () => {
    const m = await conUnaLinea();
    expect(entrar(campoPorEtiqueta(panel(), 'Documento del proveedor')).defaultPrevented).toBe(
      true,
    );
    boton(panel(), 'Registrar y recibir ahora')?.click();
    await m.esperar();
    const recibida = panel().querySelector('[data-recibida-linea]') as HTMLInputElement;
    expect(entrar(recibida).defaultPrevented).toBe(true);
    m.ctl.expectNone(`${COM}/compras`);
  });

  it('con un producto elegido sin agregar no se registra; se puede quitar', async () => {
    const m = await conUnaLinea();
    await capturarLinea(m, otro, '2', '3', 'DOS');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${COM}/compras`);
    expect(panel().querySelector('[data-error-lineas]')?.textContent).toContain('sin agregar');
    (panel().querySelector('[data-descartar-producto]') as HTMLButtonElement).click();
    await m.esperar();
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectOne(`${COM}/compras`);
  });
});
