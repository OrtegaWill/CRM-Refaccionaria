import { TestBed } from '@angular/core/testing';
import { AtajosServicio, PRESENTADOR_DE_AUTORIZACION } from '@nucleo';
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
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  PERMISOS_DE_VENTA,
  POS,
  TURNO_ABIERTO,
  calculoDePrueba,
  configurarVen,
  pulsar,
  responderCalculos,
} from '../../pruebas/ven';
import { VentaMostrador } from '../ventas/venta-mostrador';

const CAT = `${API}/cat`;
const ALTA = `${CAT}/conceptos/alta-urgente`;
const CON_ALTA = [...PERMISOS_DE_VENTA, 'cat.producto.alta_urgente'];

async function montar(
  p: string[] = CON_ALTA,
  proveedores: Parameters<typeof configurarVen>[0] = [],
) {
  const ctl = configurarVen(proveedores);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;

const dialogo = () => capa().querySelector('app-alta-urgente') as HTMLElement | null;
const enDialogo = () => dialogo() as HTMLElement;
const campo = (etiqueta: string) => campoPorEtiqueta(enDialogo(), etiqueta) as HTMLInputElement;

async function escanear(m: M, codigo: string): Promise<void> {
  const busqueda = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
  escribir(busqueda, codigo);
  pulsar('Enter', busqueda);
  await asentar(m.f);
  responderCalculos(m.ctl);
  await asentar(m.f);
}

/** Responde lo que piden al abrirse el diálogo y el alta normal. */
async function responderCatalogos(m: M, marcas: object[] = []): Promise<void> {
  const uno = (ruta: string, datos: object[]) =>
    m.ctl.expectOne((r) => r.url === `${CAT}/${ruta}`).flush(pagina(datos, 200));
  uno('categorias', [{ id: 'cg-1', clave: 'FRE', nombre: 'Frenos de prueba', activo: true }]);
  uno('marcas', marcas);
  uno('unidades', [{ id: 'um-1', clave: 'PZA', nombre: 'Pieza', activo: true }]);
  uno('impuestos', [{ id: 'im-1', clave: 'IVA', nombre: 'IVA de prueba', tasa: 16, activo: true }]);
  await asentar(m.f);
}

/** Un código que no existe y el botón «Dar de alta» de su lectura. */
async function abrirAlta(m: M): Promise<void> {
  await escanear(m, 'NUEVO-77');
  (m.el.querySelector('[data-alta-urgente]') as HTMLButtonElement).click();
  await asentar(m.f);
  await responderCatalogos(m);
}

async function capturar(m: M, omitir: 'categoria' | 'nota' | null = null): Promise<void> {
  escribir(campo('Nombre'), 'Balata de prueba');
  await elegirOpcion(() => asentar(m.f), enDialogo(), 'Unidad de medida', 'Pieza');
  if (omitir !== 'categoria')
    await elegirOpcion(() => asentar(m.f), enDialogo(), 'Categoría', 'Frenos de prueba');
  (enDialogo().querySelector('[data-impuesto="IVA"]') as HTMLInputElement).click();
  escribir(campo('Precio de venta'), '150.5');
  if (omitir !== 'nota') escribir(campo('Nota'), 'Llegó con el proveedor de prueba');
  await asentar(m.f);
}

async function enviar(m: M): Promise<void> {
  (enDialogo().querySelector('form') as HTMLFormElement).requestSubmit();
  await asentar(m.f);
}

const CUERPO = {
  codigo: 'NUEVO-77',
  nombre: 'Balata de prueba',
  unidadMedidaId: 'um-1',
  categoriaId: 'cg-1',
  impuestoIds: ['im-1'],
  precio: { importe: 150.5 },
  nota: 'Llegó con el proveedor de prueba',
};
const CREADO = {
  id: 'c-9',
  codigo: 'NUEVO-77',
  nombre: 'Balata de prueba',
  revisionEstado: 'por_revisar',
};

describe('Alta urgente en mostrador (IT-547; SPEC-CAT-003 §5 y §7)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('CP-1: desde un código no encontrado, manda el cuerpo exacto del contrato y agrega la pieza', async () => {
    const m = await montar();
    await abrirAlta(m);
    expect(campo('Código').value).toBe('NUEVO-77');
    expect(await violacionesAxe(capa())).toEqual([]);
    await capturar(m);
    await enviar(m);
    const q = m.ctl.expectOne(ALTA);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual(CUERPO);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(CREADO, { status: 201, statusText: 'x' });
    await asentar(m.f);
    expect(dialogo()).toBeNull();
    expect(m.el.querySelector('[data-linea]')?.textContent).toContain('NUEVO-77');
    expect(m.el.querySelector('[data-lectura]')).toBeNull();
    responderCalculos(m.ctl);
  });

  it('también se abre desde la búsqueda escrita sin resultados y con Alt+A', async () => {
    const m = await montar();
    escribir(m.el.querySelector('ui-busqueda input'), 'balata rara');
    await new Promise((r) => setTimeout(r, 300));
    await asentar(m.f);
    expect(m.el.querySelector('[data-alta-urgente]')).not.toBeNull();
    pulsar('a', document, { altKey: true });
    await asentar(m.f);
    await responderCatalogos(m);
    // Es una descripción, no un código.
    expect(campo('Nombre').value).toBe('balata rara');
    expect(campo('Código').value).toBe('');
  });

  it('sin el permiso no hay botón ni atajo', async () => {
    const m = await montar(PERMISOS_DE_VENTA);
    await escanear(m, 'NUEVO-77');
    expect(m.el.querySelector('[data-alta-urgente]')).toBeNull();
    expect(
      TestBed.inject(AtajosServicio)
        .visibles()
        .some((a) => a.tecla === 'Alt A'),
    ).toBe(false);
  });

  it('usa la lista con la que se calculó el ticket y no pide las listas (DEC-264)', async () => {
    const m = await montar();
    const busqueda = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(busqueda, 'COD-001');
    pulsar('Enter', busqueda);
    await asentar(m.f);
    for (const q of m.ctl.match((r) => r.url.endsWith('/precios/calcular'))) {
      const calculo = calculoDePrueba(q.request.body.lineas);
      q.flush({
        ...calculo,
        preciosConImpuesto: true,
        lineas: calculo.lineas.map((l) => ({ ...l, listaPrecioId: 'lp-venta' })),
      });
    }
    await asentar(m.f);
    await abrirAlta(m);
    expect(enDialogo().textContent).toContain('con impuestos incluidos');
    await capturar(m);
    await enviar(m);
    expect(m.ctl.expectOne(ALTA).request.body.precio).toEqual({
      listaPrecioId: 'lp-venta',
      importe: 150.5,
    });
  });

  it('DEC-268: sin ticket no pide listas y envía sin `listaPrecioId`', async () => {
    const m = await montar();
    await abrirAlta(m);
    m.ctl.expectNone((r) => r.url === `${CAT}/listas-precio`);
    expect(enDialogo().textContent).toContain('lista de mostrador');
    await capturar(m);
    await enviar(m);
    const precio = m.ctl.expectOne(ALTA).request.body.precio;
    expect(precio).toEqual({ importe: 150.5 });
    expect('listaPrecioId' in precio).toBe(false);
  });

  it.each([
    ['categoria', 'Elija la categoría'],
    ['nota', 'Escriba qué llegó'],
  ] as const)('CP: sin %s no envía', async (falta, mensaje) => {
    const m = await montar();
    await abrirAlta(m);
    await capturar(m, falta);
    await enviar(m);
    m.ctl.expectNone(ALTA);
    expect(enDialogo().textContent).toContain(mensaje);
  });

  it('el costo solo existe con cat.costo.consultar (DEC-264)', async () => {
    const sin = await montar();
    await abrirAlta(sin);
    expect(campo('Costo de referencia')).toBeNull();
    await capturar(sin);
    await enviar(sin);
    expect('costoReferencia' in sin.ctl.expectOne(ALTA).request.body).toBe(false);
    limpiar();
    localStorage.clear();
    TestBed.resetTestingModule();
    const con = await montar([...CON_ALTA, 'cat.costo.consultar']);
    await abrirAlta(con);
    await capturar(con);
    escribir(campo('Costo de referencia'), '1,5');
    await enviar(con);
    con.ctl.expectNone(ALTA);
    expect(enDialogo().textContent).toContain('punto decimal');
    escribir(campo('Costo de referencia'), '90');
    await enviar(con);
    expect(con.ctl.expectOne(ALTA).request.body.costoReferencia).toBe(90);
  });

  it('CP-2: si falla la red no se pierde lo capturado y el reintento usa la misma clave y cuerpo', async () => {
    const m = await montar();
    await abrirAlta(m);
    await capturar(m);
    await enviar(m);
    const primero = m.ctl.expectOne(ALTA);
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(enDialogo().querySelector('[data-sin-confirmar]')).not.toBeNull();
    expect(campo('Nombre').value).toBe('Balata de prueba');
    expect(campo('Nota').value).toBe('Llegó con el proveedor de prueba');
    expect(campo('Nombre').disabled).toBe(true);
    await enviar(m);
    const segundo = m.ctl.expectOne(ALTA);
    expect(segundo.request.body).toEqual(primero.request.body);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    segundo.flush(CREADO);
    await asentar(m.f);
    expect(m.el.querySelectorAll('[data-linea]')).toHaveLength(1);
    responderCalculos(m.ctl);
  });

  it.each([
    ['cat.concepto.codigo_repetido', { id: 'c-7' }],
    ['cat.codigo.repetido', { conceptoId: 'c-7', codigo: 'NUEVO-77' }],
  ])('CP-3: 409 %s ofrece «Agregar el existente» y lo agrega', async (codigo, existente) => {
    const m = await montar();
    await abrirAlta(m);
    await capturar(m);
    await enviar(m);
    m.ctl.expectOne(ALTA).flush({ codigo, existente }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(campo('Nota').value).toBe('Llegó con el proveedor de prueba');
    (enDialogo().querySelector('[data-agregar-existente]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${CAT}/conceptos/c-7`)
      .flush({ id: 'c-7', codigo: 'VIEJO-1', nombre: 'La que ya estaba', estado: 'activo' });
    await asentar(m.f);
    expect(dialogo()).toBeNull();
    expect(m.el.querySelector('[data-linea]')?.textContent).toContain('VIEJO-1');
    responderCalculos(m.ctl);
  });

  it('CP-6: sin enlace con la central ofrece el alta normal solo con permiso, con lo capturado', async () => {
    const sin = await montar();
    await abrirAlta(sin);
    await capturar(sin);
    await enviar(sin);
    const rechazo = { codigo: 'cat.alta_urgente.sin_central' };
    sin.ctl.expectOne(ALTA).flush(rechazo, { status: 409, statusText: 'x' });
    await asentar(sin.f);
    expect(enDialogo().textContent).toContain('no tiene enlace');
    expect(enDialogo().querySelector('[data-alta-normal]')).toBeNull();
    limpiar();
    localStorage.clear();
    TestBed.resetTestingModule();
    const con = await montar([...CON_ALTA, 'cat.producto.administrar']);
    await abrirAlta(con);
    await capturar(con);
    await enviar(con);
    con.ctl.expectOne(ALTA).flush(rechazo, { status: 409, statusText: 'x' });
    await asentar(con.f);
    (enDialogo().querySelector('[data-alta-normal]') as HTMLButtonElement).click();
    await asentar(con.f);
    await responderCatalogos(con);
    const panel = document.querySelector('.ui-panel-lateral') as HTMLElement;
    expect(campoPorEtiqueta(panel, 'Código interno')?.value).toBe('NUEVO-77');
    expect(campoPorEtiqueta(panel, 'Nombre')?.value).toBe('Balata de prueba');
  });

  it('CP-5: 428 abre la autorización y reenvía la misma operación', async () => {
    const m = await montar(CON_ALTA, [
      {
        provide: PRESENTADOR_DE_AUTORIZACION,
        useValue: {
          abrirDialogo: async () => ({ decision: 'autorizada', autorizacionId: 'au-1' }),
          ofrecerVolverAPedir: async () => false,
        },
      },
    ]);
    await abrirAlta(m);
    await capturar(m);
    await enviar(m);
    const primero = m.ctl.expectOne(ALTA);
    primero.flush(
      {
        tipo: 'requiere-autorizacion',
        solicitudId: 's-1',
        accion: 'cat.precio.autorizar',
        motivoRequerido: false,
      },
      { status: 428, statusText: 'x' },
    );
    await asentar(m.f);
    const segundo = m.ctl.expectOne(ALTA);
    expect(segundo.request.body).toEqual({ ...CUERPO, autorizacionId: 'au-1' });
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
  });

  it.each([
    ['nombre', () => escribir(campo('Nombre'), 'Balata de prueba')],
    ['código', () => escribir(campo('Código'), 'OTRO-1')],
    [
      'unidad',
      (m: M) => elegirOpcion(() => asentar(m.f), enDialogo(), 'Unidad de medida', 'Pieza'),
    ],
    [
      'impuestos',
      () => (enDialogo().querySelector('[data-impuesto="IVA"]') as HTMLInputElement).click(),
    ],
  ] as const)('cancelar con solo %s capturado también pregunta', async (_, llenar) => {
    const m = await montar();
    await abrirAlta(m);
    await llenar(m);
    await asentar(m.f);
    boton(enDialogo(), 'Cancelar')?.click();
    await asentar(m.f);
    expect(capa().textContent).toContain('Se pierde lo que usted escribió');
    expect(dialogo()).not.toBeNull();
  });

  it('cancelar con solo la marca elegida también pregunta', async () => {
    const m = await montar();
    await escanear(m, 'NUEVO-77');
    (m.el.querySelector('[data-alta-urgente]') as HTMLButtonElement).click();
    await asentar(m.f);
    await responderCatalogos(m, [
      { id: 'mc-1', clave: 'M1', nombre: 'Marca de prueba', activo: true },
    ]);
    await elegirOpcion(() => asentar(m.f), enDialogo(), 'Marca', 'Marca de prueba');
    boton(enDialogo(), 'Cancelar')?.click();
    await asentar(m.f);
    expect(capa().textContent).toContain('Se pierde lo que usted escribió');
  });

  it('sin escribir nada, lo que vino de la búsqueda se cierra sin preguntar', async () => {
    const m = await montar();
    await abrirAlta(m);
    boton(enDialogo(), 'Cancelar')?.click();
    await asentar(m.f);
    expect(dialogo()).toBeNull();
  });

  it('si el ticket quedó congelado, avisa que la pieza creada no entró y deja la lectura', async () => {
    const m = await montar();
    await abrirAlta(m);
    await capturar(m);
    await enviar(m);
    const carrito = m.f.componentInstance['carrito'];
    carrito.congelado.set(true);
    const avisar = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
    m.ctl.expectOne(ALTA).flush(CREADO, { status: 201, statusText: 'x' });
    await asentar(m.f);
    expect(avisar.mock.calls.map((c) => c[0]).join(' ')).toContain('no entró al ticket');
    expect(m.el.querySelector('[data-linea]')).toBeNull();
    expect(m.el.querySelector('[data-lectura]')).not.toBeNull();
  });

  it('un 422 con campo marca ese campo', async () => {
    const m = await montar();
    await abrirAlta(m);
    await capturar(m);
    escribir(campo('Código de barras'), '750000000001');
    await enviar(m);
    m.ctl.expectOne(ALTA).flush(
      {
        codigo: 'core.datos_invalidos',
        detalle: [
          { campo: 'nombre', mensaje: 'Nombre de prueba rechazado.' },
          { campo: 'codigos[0].codigo', mensaje: 'Barras de prueba rechazado.' },
        ],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    for (const [etiqueta, mensaje] of [
      ['Nombre', 'Nombre de prueba rechazado.'],
      ['Código de barras', 'Barras de prueba rechazado.'],
    ]) {
      expect(campo(etiqueta).getAttribute('aria-invalid')).toBe('true');
      expect(campo(etiqueta).closest('ui-campo')?.textContent).toContain(mensaje);
    }
    expect(campo('Nota').getAttribute('aria-invalid')).not.toBe('true');
  });

  it('el alta normal conserva código de barras y costo y enseña precio y nota', async () => {
    const m = await montar([...CON_ALTA, 'cat.producto.administrar', 'cat.costo.consultar']);
    await abrirAlta(m);
    await capturar(m);
    escribir(campo('Código de barras'), '750000000001');
    escribir(campo('Costo de referencia'), '90');
    await enviar(m);
    m.ctl
      .expectOne(ALTA)
      .flush({ codigo: 'cat.alta_urgente.sin_central' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    (enDialogo().querySelector('[data-alta-normal]') as HTMLButtonElement).click();
    await asentar(m.f);
    await responderCatalogos(m);
    const panel = document.querySelector('.ui-panel-lateral') as HTMLElement;
    expect(campoPorEtiqueta(panel, 'Código 1')?.value).toBe('750000000001');
    expect(campoPorEtiqueta(panel, 'Costo de referencia')?.value).toBe('90');
    const copia = panel.querySelector('[data-por-copiar]')?.textContent;
    expect(copia).toContain('150.5');
    expect(copia).toContain('Llegó con el proveedor de prueba');
  });

  it('cancelar con algo capturado pregunta antes de perderlo', async () => {
    const m = await montar();
    await abrirAlta(m);
    await capturar(m);
    boton(enDialogo(), 'Cancelar')?.click();
    await asentar(m.f);
    expect(capa().textContent).toContain('Se pierde lo que usted escribió');
    expect(dialogo()).not.toBeNull();
  });
});
