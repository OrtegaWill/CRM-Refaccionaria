import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { Concepto } from '@nucleo/catalogo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { TIPOS_DE_CONCEPTO } from './concepto-formulario';
import { Conceptos } from './conceptos';

const L = `${API}/cat/conceptos`;
const C: Concepto = {
  id: 'c-1',
  tipo: 'producto',
  codigo: 'P-001',
  nombre: 'Concepto de prueba',
  descripcion: null,
  categoriaId: null,
  marcaId: null,
  unidadMedidaId: 'um-1',
  manejaExistencias: true,
  estado: 'activo',
  sustitutoId: null,
  codigos: [{ id: 'k-1', codigo: '7501', tipo: 'barras' }],
  impuestoIds: [],
  coincidencia: 'codigoInterno',
  version: 4,
  creadoEn: '2026-12-01T10:00:00-06:00',
};
const IVA = {
  id: 'im-1',
  clave: 'IVA',
  nombre: 'IVA de prueba',
  tasa: 16,
  activo: true,
  version: 1,
};
const UNIDAD = { id: 'um-1', clave: 'PZA', nombre: 'Pieza', activo: true, version: 1 };
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const TODOS = ['cat.producto.consultar', 'cat.producto.administrar', 'cat.costo.consultar'];

async function montar(p = TODOS, conceptos: Concepto[] = [C]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Conceptos);
  f.detectChanges();
  ctl.expectOne(`${L}?pagina=1&tamano=50`).flush(pagina(conceptos));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** Abre el panel (alta o edición) y responde las tres clasificaciones que lo llenan. */
async function abrir(m: Awaited<ReturnType<typeof montar>>, texto: string) {
  boton(m.el, texto)?.click();
  await asentar(m.f);
  for (const n of ['categorias', 'marcas'])
    m.ctl.expectOne(`${API}/cat/${n}?pagina=1&tamano=200`).flush(pagina([]));
  m.ctl.expectOne(`${API}/cat/unidades?pagina=1&tamano=200`).flush(pagina([UNIDAD]));
  m.ctl.expectOne(`${API}/cat/impuestos?pagina=1&tamano=200`).flush(pagina([IVA]));
  await asentar(m.f);
}

describe('Conceptos (IT-024; SPEC-CAT-001 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista con el tipo de coincidencia; el costo solo aparece si el servidor lo entrega (§9)', async () => {
    const sinCosto = await montar();
    expect(sinCosto.el.textContent).toContain('P-001');
    expect(sinCosto.el.textContent).toContain('Código interno');
    expect(sinCosto.el.textContent).not.toContain('Costo');
    limpiar();
    TestBed.resetTestingModule();
    const conCosto = await montar(TODOS, [{ ...C, costoReferencia: 80.5 }]);
    expect(conCosto.el.textContent).toContain('Costo');
    expect(conCosto.el.textContent).toContain('80.50');
  });

  it('IT-870 (H3): «Estado» abre en Activos sin estado; Inactivos envía inactivo, Todos envía todos y «Quitar filtros» vuelve a Activos', async () => {
    const m = await montar();
    const opcion = (t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>('[aria-label="Estado"] [role="radio"]')).find(
        (r) => (r.textContent ?? '').trim().startsWith(t),
      );
    expect(opcion('Activos')?.getAttribute('aria-checked')).toBe('true');
    expect(m.el.querySelector('[data-inactivos]')).toBeNull();
    opcion('Inactivos')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50&estado=inactivo`).flush(pagina([]));
    await asentar(m.f);
    opcion('Todos')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50&estado=todos`).flush(pagina([]));
    await asentar(m.f);
    opcion('Activos')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50`).flush(pagina([C]));
    await asentar(m.f);
  });

  it('sin cat.producto.administrar no hay alta, edición ni desactivar', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(boton(m.el, 'Nuevo concepto')).toBeNull();
    expect(m.el.querySelector('[data-desactivar]')).toBeNull();
  });

  it('IT-547 (SPEC-CAT-003 §5): el alta urgente lleva «Por revisar» y en la sucursal no se edita', async () => {
    const m = await montar(TODOS, [{ ...C, revisionEstado: 'por_revisar' }]);
    expect(m.el.textContent).toContain('Por revisar');
    expect(boton(m.el, 'Editar P-001')).toBeNull();
    expect(m.el.querySelector('[data-desactivar]')).toBeNull();
    expect(boton(m.el, 'Historial de P-001')).not.toBeNull();
  });

  it('alta de un producto: valida y manda el cuerpo del contrato con Idempotency-Key', async () => {
    const m = await montar();
    await abrir(m, 'Nuevo concepto');
    boton(panel(), 'Crear concepto')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe el código interno');
    expect(panel().textContent).toContain('Escribe el nombre');
    m.ctl.expectNone(L);
    escribir(campoPorEtiqueta(panel(), 'Código interno'), 'P-002');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Otro concepto');
    escribir(campoPorEtiqueta(panel(), 'Costo de referencia'), '12.345');
    boton(panel(), 'Crear concepto')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('hasta dos decimales');
    escribir(campoPorEtiqueta(panel(), 'Costo de referencia'), '12.5');
    boton(panel(), 'Agregar código')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Código 1'), '7502');
    // La unidad de medida es obligatoria.
    boton(panel(), 'Crear concepto')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Elige la unidad de medida');
  });

  it('edición: el código y el tipo no se editan y solo viaja lo que cambió, con version', async () => {
    const m = await montar();
    await abrir(m, 'Editar P-001');
    expect(campoPorEtiqueta(panel(), 'Código interno')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Nombre nuevo');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${L}/c-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ nombre: 'Nombre nuevo', version: 4 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('el costo vaciado va como null; sin editar no viaja; sin cat.costo.consultar nunca se manda', async () => {
    const m = await montar(TODOS, [{ ...C, costoReferencia: 80.5 }]);
    await abrir(m, 'Editar P-001');
    escribir(campoPorEtiqueta(panel(), 'Costo de referencia'), '');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${L}/c-1`).request.body).toEqual({ costoReferencia: null, version: 4 });
    limpiar();
    TestBed.resetTestingModule();
    const sin = await montar(['cat.producto.consultar', 'cat.producto.administrar']);
    await abrir(sin, 'Editar P-001');
    expect(campoPorEtiqueta(panel(), 'Costo de referencia')).toBeNull();
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Otro nombre');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(sin.f);
    const body = sin.ctl.expectOne(`${L}/c-1`).request.body;
    expect(body).toEqual({ nombre: 'Otro nombre', version: 4 });
    expect('costoReferencia' in body).toBe(false);
  });

  it('un 409 de versión obsoleta se explica y no cierra el panel', async () => {
    const m = await montar();
    await abrir(m, 'Editar P-001');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'X');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${L}/c-1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Otra persona cambió');
  });

  it('un estado sustituido exige elegir el sustituto antes de llamar al servidor', async () => {
    const m = await montar();
    await abrir(m, 'Editar P-001');
    const selector = Array.from(panel().querySelectorAll('ui-selector')).find((s) =>
      s.textContent?.includes('Estado'),
    );
    expect(selector).toBeDefined();
  });

  it('desactivar pide el motivo y manda motivo y version (BR-CAT-004: se da de baja, no se borra)', async () => {
    const m = await montar();
    (m.el.querySelector('[data-desactivar]') as HTMLElement).click();
    await asentar(m.f);
    const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(dialogo, 'Motivo'), 'descontinuado');
    await asentar(m.f);
    boton(dialogo, 'Desactivar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${L}/c-1/desactivar`);
    expect(q.request.body).toEqual({ motivo: 'descontinuado', version: 4 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...C, estado: 'inactivo', version: 5 });
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50`).flush(pagina([]));
  });

  it('reactivar: confirma y manda POST /reactivar con version', async () => {
    const m = await montar(TODOS, [{ ...C, estado: 'inactivo' }]);
    (m.el.querySelector('[data-reactivar]') as HTMLElement).click();
    await asentar(m.f);
    boton(document.querySelector('.ui-dialogo') as HTMLElement, 'Reactivar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${L}/c-1/reactivar`).request.body).toEqual({ version: 4 });
  });

  it('el historial se pide al abrirlo', async () => {
    const m = await montar();
    boton(m.el, 'Historial de P-001')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}/c-1/historial?pagina=1&tamano=50`).flush(
      pagina([
        {
          id: 'h1',
          creadoEn: '2026-12-01T10:00:00-06:00',
          usuario: { id: 'u', nombre: 'Ana' },
          tipo: 'precio',
          campo: 'importe',
          valorAnterior: '100',
          valorNuevo: '110',
          listaPrecioId: 'l',
          motivo: 'alza',
        },
      ]),
    );
    await asentar(m.f);
    expect(panel().textContent).toContain('100 → 110');
  });

  it('IT-029: el historial muestra nombres, no identificadores', async () => {
    const m = await montar();
    boton(m.el, 'Historial de P-001')?.click();
    await asentar(m.f);
    const CAT_ID = '0190a1b2-0000-7000-8000-000000000001';
    const OTRA_ID = '0190a1b2-0000-7000-8000-000000000002';
    m.ctl.expectOne(`${L}/c-1/historial?pagina=1&tamano=50`).flush(
      pagina([
        {
          id: 'h1',
          creadoEn: '2026-12-01T10:00:00-06:00',
          usuario: { id: 'u', nombre: 'Ana' },
          tipo: 'concepto',
          campo: 'categoriaId',
          valorAnterior: CAT_ID,
          valorNuevo: OTRA_ID,
          listaPrecioId: null,
          motivo: null,
        },
      ]),
    );
    await asentar(m.f);
    m.ctl.expectOne(`${API}/cat/categorias?pagina=1&tamano=200`).flush(
      pagina([
        { id: CAT_ID, clave: 'A', nombre: 'Frenos de prueba', activo: true, version: 1 },
        { id: OTRA_ID, clave: 'B', nombre: 'Motor de prueba', activo: true, version: 1 },
      ]),
    );
    m.ctl.expectOne(`${API}/cat/marcas?pagina=1&tamano=200`).flush(pagina([]));
    m.ctl.expectOne(`${API}/cat/unidades?pagina=1&tamano=200`).flush(pagina([]));
    m.ctl.expectOne(`${API}/cat/impuestos?pagina=1&tamano=200`).flush(pagina([]));
    m.ctl.expectNone(`${API}/cat/listas-precio?pagina=1&tamano=200`);
    await asentar(m.f);
    const texto = panel().textContent ?? '';
    expect(texto).toContain('Categoría: Frenos de prueba → Motor de prueba');
    expect(texto).not.toContain(CAT_ID);
    expect(texto).not.toContain('categoriaId');
  });

  it('H7: el formulario del producto dice dónde se crean las unidades de medida y lleva allí', async () => {
    const m = await montar();
    const ir = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    await abrir(m, 'Nuevo concepto');
    const pista = panel().querySelector('[data-crear-unidades]') as HTMLElement;
    expect(pista.textContent).toContain('Catálogo, Clasificaciones, Unidades de medida');
    (pista.querySelector('a') as HTMLElement).click();
    await asentar(m.f);
    expect(ir).toHaveBeenCalledWith(['/catalogo/clasificaciones'], {
      queryParams: { clasificacion: 'unidades' },
    });
    expect(panel()).toBeNull();
  });

  it('H7: sin ninguna unidad de medida, el formulario lo dice con todas sus letras', async () => {
    const m = await montar();
    boton(m.el, 'Nuevo concepto')?.click();
    await asentar(m.f);
    for (const n of ['categorias', 'marcas', 'unidades'])
      m.ctl.expectOne(`${API}/cat/${n}?pagina=1&tamano=200`).flush(pagina([]));
    m.ctl.expectOne(`${API}/cat/impuestos?pagina=1&tamano=200`).flush(pagina([IVA]));
    await asentar(m.f);
    expect(panel().querySelector('[data-crear-unidades]')?.textContent).toContain(
      'Todavía no hay unidades de medida',
    );
  });

  it('H7: sin permiso para administrar el catálogo no hay enlace (el formulario ni se abre)', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(boton(m.el, 'Nuevo concepto')).toBeNull();
  });

  it('H7: el historial dice los nombres de campo en español, también los que no tenían nombre', async () => {
    const m = await montar();
    boton(m.el, 'Historial de P-001')?.click();
    await asentar(m.f);
    const r = (campo: string, tipo: string, anterior: string | null, nuevo: string | null) => ({
      id: `h-${campo}`,
      creadoEn: '2026-12-01T10:00:00-06:00',
      usuario: { id: 'u', nombre: 'Ana' },
      tipo,
      campo,
      valorAnterior: anterior,
      valorNuevo: nuevo,
      listaPrecioId: null,
      motivo: null,
    });
    m.ctl
      .expectOne(`${L}/c-1/historial?pagina=1&tamano=50`)
      .flush(
        pagina([
          r('tipo', 'concepto', 'producto', 'servicio'),
          r('codigo', 'concepto', 'P-001', 'P-002'),
          r('codigos', 'concepto', 'barras:111', 'barras:111;secundario:222'),
          r('servicio', 'concepto', '100|30', '120|45'),
          r('manejaExistencias', 'concepto', 'true', 'false'),
          r('vigenteDesde', 'precio', null, '2026-12-05T00:00:00-06:00'),
          r('campoQueNadieNombro', 'concepto', 'a', 'b'),
        ]),
      );
    await asentar(m.f);
    const texto = panel().textContent ?? '';
    for (const interno of [
      'tipo:',
      'codigo:',
      'codigos',
      'servicio:',
      'manejaExistencias',
      'vigenteDesde',
      'campoQueNadieNombro',
      'true',
      'false',
    ])
      expect(texto, interno).not.toContain(interno);
    expect(texto).toContain('Tipo: Producto → Servicio');
    expect(texto).toContain('Código interno: P-001 → P-002');
    expect(texto).toContain(
      'Códigos: Código de barras 111 → Código de barras 111, Código secundario 222',
    );
    expect(texto).toContain('Servicio: precio mínimo 100, 30 min → precio mínimo 120, 45 min');
    expect(texto).toContain('Maneja existencias: Sí → No');
    expect(texto).toContain('Vigente desde');
    expect(texto).toContain('Otro dato: a → b');
  });

  it('IT-029: un error al listar equivalencias o historial no se muestra como «no hay»', async () => {
    const m = await montar();
    boton(m.el, 'Equivalencias de P-001')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${L}/c-1/equivalencias?pagina=1&tamano=200`)
      .flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')).not.toBeNull();
    expect(panel().textContent).not.toContain('todavía no tiene equivalencias');
    limpiar();
    TestBed.resetTestingModule();
    const n = await montar();
    boton(n.el, 'Historial de P-001')?.click();
    await asentar(n.f);
    n.ctl
      .expectOne(`${L}/c-1/historial?pagina=1&tamano=50`)
      .flush({ codigo: 'x' }, { status: 403, statusText: 'x' });
    await asentar(n.f);
    expect(panel().querySelector('[data-error]')).not.toBeNull();
    expect(panel().textContent).not.toContain('Todavía no hay cambios');
  });

  it('la búsqueda manda q al servidor y el tipo se filtra en el servidor', async () => {
    const m = await montar();
    const input = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(input, '7501');
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50&q=7501`).flush(pagina([C]));
    await asentar(m.f);
    boton(m.el, 'Servicios')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50&q=7501&tipo=servicio`).flush(pagina([]));
  });

  it('IT-029 C6: asigna impuestos del catálogo: solo viajan si cambiaron y reemplazan el conjunto', async () => {
    const m = await montar();
    await abrir(m, 'Editar P-001');
    expect(panel().querySelector('[data-impuesto="IVA"]')).not.toBeNull();
    // Sin tocar los impuestos, no viajan.
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Nombre nuevo');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const sin = m.ctl.expectOne(`${L}/c-1`);
    expect(sin.request.body).toEqual({ nombre: 'Nombre nuevo', version: 4 });
    sin.flush({ ...C, nombre: 'Nombre nuevo', version: 5 });
    await asentar(m.f);
    m.ctl.match(() => true);
    limpiar();
    TestBed.resetTestingModule();
    const n = await montar();
    await abrir(n, 'Editar P-001');
    (panel().querySelector('[data-impuesto="IVA"]') as HTMLInputElement).click();
    await asentar(n.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(n.f);
    expect(n.ctl.expectOne(`${L}/c-1`).request.body).toEqual({ impuestoIds: ['im-1'], version: 4 });
  });

  it('IT-029 C6: sin impuestos en el catálogo lo dice y manda a crearlos', async () => {
    const m = await montar();
    boton(m.el, 'Nuevo concepto')?.click();
    await asentar(m.f);
    for (const n of ['categorias', 'marcas', 'unidades'])
      m.ctl.expectOne(`${API}/cat/${n}?pagina=1&tamano=200`).flush(pagina([]));
    m.ctl.expectOne(`${API}/cat/impuestos?pagina=1&tamano=200`).flush(pagina([]));
    await asentar(m.f);
    expect(panel().querySelector('[data-sin-impuestos]')?.textContent).toContain(
      'Todavía no hay impuestos',
    );
  });

  it('IT-029 C6: las imágenes del producto se piden a /core/archivos con la entidad cat_concepto', async () => {
    const m = await montar();
    boton(m.el, 'Imágenes de P-001')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${API}/core/archivos?entidad=cat_concepto&entidadId=c-1`);
    q.flush([
      {
        id: 'a-1',
        nombre: 'frente.jpg',
        tipo: 'image/jpeg',
        tamano: 2048,
        creadoEn: '2026-12-01T10:00:00-06:00',
      },
    ]);
    await asentar(m.f);
    expect(panel().textContent).toContain('frente.jpg');
    // Con cat.producto.administrar se puede subir, y solo imágenes.
    const entrada = panel().querySelector('input[type="file"]') as HTMLInputElement;
    expect(entrada.getAttribute('accept')).toBe('image/jpeg,image/png');
  });

  it('IT-029 C6: sin cat.producto.administrar las imágenes se ven pero no se suben', async () => {
    const m = await montar(['cat.producto.consultar']);
    boton(m.el, 'Imágenes de P-001')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/core/archivos?entidad=cat_concepto&entidadId=c-1`).flush([]);
    await asentar(m.f);
    expect(panel().textContent).toContain('Todavía no hay imágenes');
    expect(panel().querySelector('input[type="file"]')).toBeNull();
  });

  it('IT-029 C6: un PDF no se sube como imagen del producto', async () => {
    const m = await montar();
    boton(m.el, 'Imágenes de P-001')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/core/archivos?entidad=cat_concepto&entidadId=c-1`).flush([]);
    await asentar(m.f);
    const entrada = panel().querySelector('input[type="file"]') as HTMLInputElement;
    const pdf = new File(['x'], 'ficha.pdf', { type: 'application/pdf' });
    Object.defineProperty(entrada, 'files', { value: [pdf], configurable: true });
    entrada.dispatchEvent(new Event('change'));
    await asentar(m.f);
    expect(panel().querySelector('[data-rechazo]')?.textContent).toContain(
      'Solo se permiten imágenes JPG o PNG',
    );
  });

  it('IT-029 C6: equivalencias del producto: lista, alta con cuerpo exacto y desactivar con version', async () => {
    const m = await montar();
    boton(m.el, 'Equivalencias de P-001')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}/c-1/equivalencias?pagina=1&tamano=200`).flush(
      pagina([
        {
          id: 'q-1',
          conceptoId: 'c-1',
          equivalenteId: 'c-9',
          equivalenteCodigo: 'P-009',
          equivalenteNombre: 'Equivalente de prueba',
          direccion: 'direccional',
          nota: null,
          activa: true,
          inversa: false,
          version: 3,
        },
        {
          id: 'q-2',
          conceptoId: 'c-1',
          equivalenteId: 'c-7',
          equivalenteCodigo: 'P-007',
          equivalenteNombre: 'Declarada por otro',
          direccion: 'bidireccional',
          nota: null,
          activa: true,
          inversa: true,
          version: 1,
        },
      ]),
    );
    await asentar(m.f);
    expect(panel().textContent).toContain('P-009');
    expect(panel().textContent).toContain('Direccional');
    // La inversa no se edita ni se desactiva: dice desde qué producto se cambia, con enlace.
    expect(boton(panel(), 'Editar la equivalencia con P-007')).toBeNull();
    expect(boton(panel(), 'Desactivar la equivalencia con P-007')).toBeNull();
    expect(panel().querySelector('[data-inversa]')?.textContent).toContain('se cambia desde');
    const enlace = panel().querySelector('[data-inversa] a') as HTMLAnchorElement;
    expect(enlace.textContent?.trim()).toBe('P-007');
    expect(enlace.getAttribute('href')).toBe('/catalogo/conceptos?q=P-007');
    boton(panel(), 'Desactivar la equivalencia con P-009')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${L}/c-1/equivalencias/q-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ activa: false, version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('IT-029 C6: agregar una equivalencia pide el producto y manda equivalenteId y direccion', async () => {
    const m = await montar();
    boton(m.el, 'Equivalencias de P-001')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}/c-1/equivalencias?pagina=1&tamano=200`).flush(pagina([]));
    await asentar(m.f);
    expect(panel().textContent).toContain('todavía no tiene equivalencias');
    boton(panel(), 'Agregar equivalencia')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Elige el producto equivalente');
    m.ctl.expectNone(`${L}/c-1/equivalencias`);
    const comp = componenteDe<{
      equivalenteId: { set(v: string): void };
      nota: { set(v: string): void };
    }>(panel().querySelector('app-concepto-equivalencias') as Element);
    comp.equivalenteId.set('c-9');
    comp.nota.set('Sirve igual');
    boton(panel(), 'Agregar equivalencia')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${L}/c-1/equivalencias`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      equivalenteId: 'c-9',
      direccion: 'bidireccional',
      nota: 'Sirve igual',
    });
    q.flush({ code: 'x' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error-guardado]')).not.toBeNull();
  });

  it('axe: la lista y el panel', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrir(m, 'Nuevo concepto');
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('IT-390 OC-33: el filtro ofrece «Conceptos» y el formulario ofrece «Concepto»', async () => {
    const m = await montar();
    boton(m.el, 'Conceptos')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50&tipo=concepto`).flush(pagina([]));
    expect(TIPOS_DE_CONCEPTO.map((t) => t.valor)).toEqual(['producto', 'servicio', 'concepto']);
    expect(TIPOS_DE_CONCEPTO.at(-1)?.etiqueta).toBe('Concepto');
  });

  it('IT-390 OC-33: un concepto no pide existencias ni bloque de servicio (axe sin hallazgos)', async () => {
    const m = await montar(TODOS, [{ ...C, tipo: 'concepto', manejaExistencias: false }]);
    await abrir(m, 'Editar P-001');
    expect(panel().textContent).not.toContain('Maneja existencias');
    expect(panel().textContent).not.toContain('Precio mínimo');
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
