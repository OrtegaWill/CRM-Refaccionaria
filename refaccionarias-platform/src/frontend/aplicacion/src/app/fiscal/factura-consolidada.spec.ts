import { TestRequest } from '@angular/common/http/testing';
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
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { FacturaConsolidada } from './factura-consolidada';

const F = `${API}/fis`;
const TODOS = [
  'fis.factura.emitir',
  'fis.comprobante.consultar',
  'rep.ventas.consultar',
  'ter.tercero.consultar',
];

// Datos inventados.
const RECEPTOR = {
  terceroId: 'cli-1',
  rfc: 'AAA010101AAA',
  nombre: 'CLIENTE FICTICIO',
  regimenFiscal: 'R-1',
  codigoPostal: '00000',
  usoHabitual: 'U-1',
  version: 3,
};
const tercero = (id: string, nombre: string, esPublicoGeneral = false) => ({
  id,
  nombre,
  esPublicoGeneral,
  estado: 'activo',
  identificadorFiscal: null,
});
const doc = (n: number, total = 10) => ({
  id: `d-${n}`,
  folio: `V-${String(n).padStart(3, '0')}`,
  estado: 'confirmado',
  cliente: { id: 'cli-1', nombre: 'CLIENTE FICTICIO' },
  vendedor: { id: 'u-1', nombre: 'Ana' },
  total,
  saldoPorPagar: 0,
  aCredito: false,
  creadoEn: '2026-11-05T10:00:00',
});
type Doc = ReturnType<typeof doc>;

async function montar(p: readonly string[] = TODOS) {
  const ctl = configurar([], { banderas: { fis: true, venPos: true } } as never);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(FacturaConsolidada);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  return { ctl, el, ver: () => asentar(f) };
}
type Montaje = Awaited<ReturnType<typeof montar>>;

const texto = (el: ParentNode, s: string) => el.querySelector(s)?.textContent ?? '';
const casilla = (m: Montaje, folio: string) =>
  m.el.querySelector(`input[aria-label="Marcar ${folio}"]`) as HTMLInputElement;
const clave = (p: TestRequest) => p.request.headers.get('Idempotency-Key');

async function elegirCliente(m: Montaje, receptor: object | null = RECEPTOR, id = 'cli-1') {
  escribir(campoPorEtiqueta(m.el, 'Buscar a quien pide la factura'), 'ficticio');
  (m.el.querySelector('[data-buscar-receptor]') as HTMLButtonElement).click();
  await m.ver();
  m.ctl
    .expectOne((r) => r.url === `${API}/ter/terceros`)
    .flush({
      datos: [
        tercero('cli-1', 'CLIENTE FICTICIO'),
        tercero('cli-2', 'OTRO FICTICIO'),
        tercero('pg', 'PUBLICO FICTICIO', true),
      ],
      pagina: 1,
      tamano: 20,
      total: 3,
    });
  await m.ver();
  // D4: el «público en general» no se ofrece.
  expect(boton(m.el, 'PUBLICO FICTICIO')).toBeNull();
  boton(m.el, id === 'cli-1' ? 'Facturar a CLIENTE FICTICIO' : 'Facturar a OTRO FICTICIO')!.click();
  await m.ver();
  const r = m.ctl.expectOne(`${F}/receptores/${id}`);
  if (receptor) r.flush(receptor);
  else r.flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
  await m.ver();
}

function responderLista(m: Montaje, datos: readonly Doc[], total: number, pagina = 1) {
  const r = m.ctl.expectOne((x) => x.url === `${API}/ven/documentos`);
  expect(r.request.params.get('pagina')).toBe(String(pagina));
  r.flush({ datos, pagina, tamano: 25, total });
  return r;
}

async function responderEstados(m: Montaje, datos: readonly Doc[], amparados: string[] = []) {
  await m.ver();
  for (const d of datos) {
    m.ctl
      .expectOne(`${F}/documentos/${d.id}`)
      .flush(
        amparados.includes(d.id)
          ? { documentoId: d.id, amparado: true, comprobanteId: 'c-viejo', estado: 'timbrado' }
          : { documentoId: d.id, amparado: false },
      );
  }
  await m.ver();
}

async function consultar(
  m: Montaje,
  datos: readonly Doc[],
  total = datos.length,
  amparados: string[] = [],
) {
  escribir(campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)'), '2026-11-01');
  escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), '2026-11-30');
  (m.el.querySelector('[data-consultar]') as HTMLButtonElement).click();
  await m.ver();
  const r = responderLista(m, datos, total);
  await responderEstados(m, datos, amparados);
  return r;
}

async function irA(
  m: Montaje,
  sel: '[data-siguiente]' | '[data-anterior]',
  datos: readonly Doc[],
  total: number,
  pagina: number,
) {
  (m.el.querySelector(sel) as HTMLButtonElement).click();
  await m.ver();
  responderLista(m, datos, total, pagina);
  await responderEstados(m, datos);
}

async function marcar(m: Montaje, folio: string) {
  casilla(m, folio).click();
  await m.ver();
}

/** Pulsa «Emitir factura consolidada» y confirma; devuelve el POST. */
async function emitir(m: Montaje): Promise<TestRequest> {
  (m.el.querySelector('[data-facturar]') as HTMLButtonElement).click();
  await m.ver();
  boton(capa(), 'Emitir')!.click();
  await m.ver();
  return m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes/consolidado` });
}

const COMPROBANTE = {
  id: 'cc-1',
  tipo: 'ingreso',
  estado: 'pendiente',
  serie: 'F',
  folio: '000010',
  documentos: [],
};

describe('Factura consolidada (IT-621; SPEC-VEN-004 §5 a §8, US-VEN-030b)', () => {
  afterEach(limpiar);

  it('AC-V2-11: lista, conserva lo marcado entre páginas, suma con decimales y envía el cuerpo exacto', async () => {
    const m = await montar();
    await elegirCliente(m);
    const pagina1 = [doc(1, 0.1), doc(2, 5), doc(3, 7)];
    const lista = await consultar(m, pagina1, 26, ['d-2']);
    expect(lista.request.params.get('clienteId')).toBe('cli-1');
    expect(lista.request.params.get('estado')).toBe('confirmado');
    expect(lista.request.params.get('tamano')).toBe('25');
    expect(lista.request.params.get('desde')).toBe('2026-11-01');
    expect(lista.request.params.get('hasta')).toBe('2026-11-30');
    // Lo ya amparado se ve y no se marca.
    expect(texto(m.el, '[data-fila="d-2"]')).toContain('Ya facturado');
    expect(casilla(m, 'V-002').disabled).toBe(true);
    casilla(m, 'V-002').click();
    await m.ver();
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 0');
    await marcar(m, 'V-001');
    await irA(m, '[data-siguiente]', [doc(26, 0.2)], 26, 2);
    await marcar(m, 'V-026');
    // 0.1 + 0.2 suma 0.30, no 0.30000000000000004.
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 2');
    expect(texto(m.el, '[data-resumen]')).toContain('0.30');
    expect(texto(m.el, '[data-devoluciones]')).toContain('notas de crédito');
    expect(campoPorEtiqueta(m.el, 'Uso del CFDI')!.value).toBe('U-1');
    expect(await violacionesAxe(m.el)).toEqual([]);
    const p = await emitir(m);
    expect(p.request.body).toEqual({
      comprobanteId: expect.stringMatching(/^[0-9a-f-]{36}$/),
      clienteId: 'cli-1',
      documentoIds: ['d-1', 'd-26'],
      usoCfdi: 'U-1',
    });
    expect(clave(p)).toBeTruthy();
    p.flush({ ...COMPROBANTE, id: p.request.body.comprobanteId }, { status: 201, statusText: 'x' });
    await m.ver();
    // Se abre el detalle del comprobante con su estado y la página se vuelve a consultar.
    m.ctl.expectOne(`${F}/comprobantes/${p.request.body.comprobanteId}`);
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 0');
    m.ctl.match(() => true);
  });

  it('confirmar es previo: cancelar la confirmación no envía nada', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1)]);
    await marcar(m, 'V-001');
    (m.el.querySelector('[data-facturar]') as HTMLButtonElement).click();
    await m.ver();
    boton(capa(), 'Cancelar')!.click();
    await m.ver();
    m.ctl.expectNone(`${F}/comprobantes/consolidado`);
  });

  it('cambiar de cliente vacía la selección y lo consultado', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1), doc(2)]);
    await marcar(m, 'V-001');
    await marcar(m, 'V-002');
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 2');
    (m.el.querySelector('[data-cambiar-cliente]') as HTMLButtonElement).click();
    await m.ver();
    await elegirCliente(m, { ...RECEPTOR, terceroId: 'cli-2' }, 'cli-2');
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 0');
    expect(m.el.querySelector('[data-documentos]')).toBeNull();
  });

  it('con la respuesta perdida se repite el mismo cuerpo con la misma clave; nada se edita mientras', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1), doc(2)]);
    await marcar(m, 'V-001');
    const primero = await emitir(m);
    primero.error(new ProgressEvent('error'), { status: 0 });
    await m.ver();
    expect(m.el.querySelector('[data-sin-respuesta]')).not.toBeNull();
    expect(casilla(m, 'V-002').disabled).toBe(true);
    expect(casilla(m, 'V-001').disabled).toBe(true);
    expect((m.el.querySelector('[data-cambiar-cliente]') as HTMLButtonElement).disabled).toBe(true);
    expect((m.el.querySelector('[data-facturar]') as HTMLButtonElement).disabled).toBe(true);
    boton(m.el, 'Repetir el mismo envío')!.click();
    await m.ver();
    const segundo = m.ctl.expectOne(`${F}/comprobantes/consolidado`);
    expect(segundo.request.body).toEqual(primero.request.body);
    expect(clave(segundo)).toBe(clave(primero));
    segundo.flush({ yaExistia: true, comprobante: { ...COMPROBANTE, estado: 'timbrado' } });
    await m.ver();
    m.ctl.expectOne(`${F}/comprobantes/cc-1`);
    expect(m.el.querySelector('[data-sin-respuesta]')).toBeNull();
    m.ctl.match(() => true);
  });

  it('IT-768: la marca de fila se anuncia con role status (aviso cortés, no alert)', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1), doc(2)]);
    await marcar(m, 'V-001');
    await marcar(m, 'V-002');
    const p = await emitir(m);
    p.flush(
      {
        codigo: 'BR-FIS-002',
        comprobante: {
          ...COMPROBANTE,
          id: 'c-otro',
          folio: '000009',
          documentos: [
            { documentoId: 'd-2', folio: 'V-002', papel: 'ampara', total: 10, activo: true },
          ],
        },
      },
      { status: 409, statusText: 'x' },
    );
    await m.ver();
    const marca = m.el.querySelector('[data-fila="d-2"] [data-marca]');
    expect(marca?.textContent).toContain('F000009');
    expect(marca?.getAttribute('role')).toBe('status');
  });

  it('AC-V2-12 BR-FIS-002 (otra persona facturó uno a la vez): marca el documento y conserva la selección', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1), doc(2)]);
    await marcar(m, 'V-001');
    await marcar(m, 'V-002');
    const p = await emitir(m);
    p.flush(
      {
        codigo: 'BR-FIS-002',
        comprobante: {
          ...COMPROBANTE,
          id: 'c-otro',
          folio: '000009',
          documentos: [
            { documentoId: 'd-2', folio: 'V-002', papel: 'ampara', total: 10, activo: true },
          ],
        },
      },
      { status: 409, statusText: 'x' },
    );
    await m.ver();
    expect(texto(m.el, '[data-error]')).toContain('una sola vez');
    expect(texto(m.el, '[data-fila="d-2"] [data-marca]')).toContain('F000009');
    expect(texto(m.el, '[data-marcas]')).toContain('V-002');
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 2');
    // Se puede desmarcar, pero ya no volver a marcar.
    await marcar(m, 'V-002');
    expect(casilla(m, 'V-002').disabled).toBe(true);
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 1');
  });

  it('AC-V2-13: otro cliente y factura global marcan el documento del error; la selección sigue', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1), doc(2)]);
    await marcar(m, 'V-001');
    await marcar(m, 'V-002');
    const p = await emitir(m);
    p.flush(
      { codigo: 'fis.documento.otro_cliente', documentoId: 'd-1' },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    expect(texto(m.el, '[data-error]')).toContain('otro cliente');
    expect(texto(m.el, '[data-fila="d-1"] [data-marca]')).toContain('otro cliente');
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 2');
    const q = await emitir(m);
    expect(q.request.body.documentoIds).toEqual(['d-1', 'd-2']);
    expect(clave(q)).not.toBe(clave(p));
    q.flush(
      { codigo: 'fis.documento.en_factura_global', documentoId: 'd-2' },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    expect(texto(m.el, '[data-fila="d-2"] [data-marca]')).toContain('factura global');
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 2');
  });

  it('fis.forma_pago.requerida: ofrece sus opciones y el siguiente envío lleva la elegida', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1)]);
    await marcar(m, 'V-001');
    const p = await emitir(m);
    p.flush(
      { codigo: 'fis.forma_pago.requerida', opciones: ['P-1', 'P-2'] },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    m.ctl
      .expectOne((r) => r.url.endsWith('/core/sesiones/contexto'))
      .flush({
        empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
        sucursal: {
          id: 's-1',
          codigo: 'CEN',
          nombre: 'Centro',
          zonaHoraria: 'America/Mexico_City',
        },
      });
    await m.ver();
    m.ctl
      .expectOne((r) => r.url === `${F}/catalogos/c_FormaPago`)
      .flush({ datos: [{ clave: 'P-2', descripcion: 'Forma ficticia dos' }], total: 1 });
    await m.ver();
    expect(texto(m.el, '[data-formas]')).toContain('Forma ficticia dos');
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 1');
    (m.el.querySelector('[data-facturar]') as HTMLButtonElement).click();
    await m.ver();
    expect(texto(m.el, '[data-error]')).toContain('Elige la forma de pago');
    (m.el.querySelector('input[value="P-2"]') as HTMLInputElement).click();
    await m.ver();
    const q = await emitir(m);
    expect(q.request.body.formaPago).toBe('P-2');
    expect(q.request.body.comprobanteId).not.toBe(p.request.body.comprobanteId);
  });

  it('BR-FIS-001: sin datos fiscales ofrece el formulario de receptor y la selección se conserva', async () => {
    const m = await montar();
    await elegirCliente(m);
    await consultar(m, [doc(1)]);
    await marcar(m, 'V-001');
    const p = await emitir(m);
    p.flush({ codigo: 'BR-FIS-001' }, { status: 422, statusText: 'x' });
    await m.ver();
    expect(m.el.querySelector('[data-sin-datos]')).not.toBeNull();
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 1');
    (m.el.querySelector('[data-capturar]') as HTMLButtonElement).click();
    await m.ver();
    expect(capa().textContent).toContain('Datos fiscales del cliente');
    m.ctl.match(() => true);
  });

  it('BR-FIS-001: un cliente sin receptor muestra el aviso desde el principio', async () => {
    const m = await montar();
    await elegirCliente(m, null);
    expect(texto(m.el, '[data-sin-datos]')).toContain('factura global');
    expect(m.el.querySelector('[data-facturar]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('tope de 100 documentos: al llegar, lo libre ya no se marca y lo marcado sí se desmarca', async () => {
    const m = await montar();
    await elegirCliente(m);
    const pagina = (n: number) => Array.from({ length: 25 }, (_, i) => doc(n * 25 + i + 1));
    await consultar(m, pagina(0), 101);
    for (let n = 0; n < 4; n++) {
      if (n > 0) await irA(m, '[data-siguiente]', pagina(n), 101, n + 1);
      for (const d of pagina(n)) casilla(m, d.folio).click();
      await m.ver();
    }
    expect(texto(m.el, '[data-resumen]')).toContain('Marcados: 100');
    expect(m.el.querySelector('[data-tope]')).not.toBeNull();
    await irA(m, '[data-siguiente]', [doc(101)], 101, 5);
    expect(casilla(m, 'V-101').disabled).toBe(true);
    await irA(m, '[data-anterior]', pagina(3), 101, 4);
    expect(casilla(m, 'V-100').disabled).toBe(false);
  });

  it('L29: el estado de cada fila llega en cualquier orden y uno de una consulta anterior no cuenta', async () => {
    const m = await montar();
    await elegirCliente(m);
    escribir(campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)'), '2026-11-01');
    escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), '2026-11-30');
    (m.el.querySelector('[data-consultar]') as HTMLButtonElement).click();
    await m.ver();
    responderLista(m, [doc(1), doc(2)], 2);
    await m.ver();
    const viejo1 = m.ctl.expectOne(`${F}/documentos/d-1`);
    m.ctl.expectOne(`${F}/documentos/d-2`).flush({ documentoId: 'd-2', amparado: false });
    await m.ver();
    expect(casilla(m, 'V-002').disabled).toBe(false);
    expect(casilla(m, 'V-001').disabled).toBe(true);
    // Se vuelve a consultar antes de que llegue el estado viejo de d-1.
    (m.el.querySelector('[data-consultar]') as HTMLButtonElement).click();
    await m.ver();
    responderLista(m, [doc(1)], 1);
    await m.ver();
    m.ctl
      .expectOne(`${F}/documentos/d-1`)
      .flush({ documentoId: 'd-1', amparado: true, comprobanteId: 'c-viejo' });
    await m.ver();
    viejo1.flush({ documentoId: 'd-1', amparado: false });
    await m.ver();
    expect(texto(m.el, '[data-fila="d-1"]')).toContain('Ya facturado');
    expect(casilla(m, 'V-001').disabled).toBe(true);
  });

  it('sin rep.ventas.consultar (D3) o sin fis.factura.emitir no se ofrece nada', async () => {
    for (const falta of ['rep.ventas.consultar', 'fis.factura.emitir']) {
      TestBed.resetTestingModule();
      const m = await montar(TODOS.filter((p) => p !== falta));
      expect(m.el.querySelector('[data-sin-permiso]')).not.toBeNull();
      expect(m.el.querySelector('app-elegir-receptor')).toBeNull();
      m.ctl.verify();
      limpiar();
    }
  });
});
