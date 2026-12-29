import { TestRequest } from '@angular/common/http/testing';
import { ApplicationRef, Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SuperposicionServicio } from '@ui';
import { MENSAJES_FIS } from '@nucleo/fiscal';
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
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';
import { hoy } from './campo-de-clave';
import { INTERVALOS_FISCALES, estadoEnLaVenta } from './comprobante-comun';
import { EstadoFiscal } from './estado-fiscal';
import { Facturas } from './facturas';

const F = `${API}/fis`;
const DOC = `${API}/ven/documentos/d-1`;
const TODOS = ['fis.factura.emitir', 'fis.comprobante.consultar', 'ven.venta.crear'];

// Datos inventados: ninguna clave es del SAT ni de un negocio real.
const LISTA = {
  lista: true,
  faltantes: [],
  ambiente: 'pruebas',
  cola: { detenida: false, pendientes: 0, porConfirmar: 0 },
};
const VENTA = {
  id: 'd-1',
  folio: 'V-001',
  estado: 'confirmado',
  cliente: { id: 't-1', nombre: 'Cliente ficticio' },
  vendedor: { id: 'u-1', nombre: 'Vendedor ficticio' },
  moneda: 'MXN',
  total: 2417.63,
  saldoPorPagar: 0,
  aCredito: false,
  lineas: [],
  version: 4,
};
const RECEPTOR = {
  terceroId: 't-1',
  rfc: 'AAA010101AAA',
  nombre: 'CLIENTE FICTICIO',
  regimenFiscal: 'R-1',
  codigoPostal: '00000',
  usoHabitual: 'U-1',
  version: 7,
};
const COMPROBANTE = {
  id: 'f-1',
  tipo: 'ingreso',
  estado: 'pendiente',
  requiereAtencion: false,
  ambiente: 'pruebas',
  serie: 'F',
  folio: '000001',
  fecha: '2026-12-03T10:00:00',
  uuid: null,
  emisor: {
    rfc: 'BBB010101BBB',
    nombre: 'EMISOR FICTICIO',
    regimenFiscal: 'R-2',
    lugarExpedicion: '00001',
  },
  receptor: {
    terceroId: 't-1',
    rfc: 'AAA010101AAA',
    nombre: 'CLIENTE FICTICIO',
    regimenFiscal: 'R-1',
    codigoPostal: '00000',
  },
  usoCfdi: 'U-1',
  formaPago: 'P-1',
  metodoPago: 'M-1',
  moneda: 'MXN',
  subtotal: 2084.16,
  descuento: 0,
  impuestos: 333.47,
  total: 2417.63,
  documentos: [
    { documentoId: 'd-1', folio: 'V-001', papel: 'ampara', total: 2417.63, activo: true },
  ],
  relacionados: [],
  acciones: [],
  version: 1,
  creadoEn: '2026-12-03T10:00:00-06:00',
};
const TIMBRADO = {
  ...COMPROBANTE,
  estado: 'timbrado',
  uuid: '00000000-0000-0000-0000-0000000000aa',
};

@Component({
  imports: [EstadoFiscal],
  template: `<app-estado-fiscal documentoId="d-1" [facturable]="facturable()" />`,
})
class Anfitrion {
  readonly facturable = signal(true);
}

const encendida = { banderas: { fis: true } };
const rapido = [{ provide: INTERVALOS_FISCALES, useValue: { dialogo: 30, lista: 60_000 } }];
const esperar = (ms: number) => new Promise<void>((r) => setTimeout(r, ms));
/**
 * Pausa de la vista previa con reloj simulado: solo vence cuando la prueba lo avanza.
 * Mientras está simulado no se puede usar `m.ver()` (espera con el reloj): se pinta con `pintar()`.
 */
const simularReloj = () => vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
const pintar = () => TestBed.inject(ApplicationRef).tick();

async function montar(
  p: readonly string[] = TODOS,
  entorno: object = encendida,
  prov = [] as never[],
) {
  const ctl = configurar([], entorno, prov);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Anfitrion);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  return { f, ctl, el, ver: () => asentar(f) };
}

type Montaje = Awaited<ReturnType<typeof montar>>;

/** El contexto de sesión del que sale el «hoy» con el que se pregunta el catálogo (IT-565). */
async function responderZona(m: Montaje, zonaHoraria = 'America/Mexico_City') {
  m.ctl
    .expectOne((r) => r.url.endsWith('/core/sesiones/contexto'))
    .flush({
      empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
      sucursal: { id: 's-1', codigo: 'CEN', nombre: 'Centro', zonaHoraria },
    });
  await m.ver();
}

const estado = (m: Montaje, cuerpo: object = { documentoId: 'd-1', amparado: false }) =>
  m.ctl.expectOne(`${F}/documentos/d-1`).flush(cuerpo);

const REVISION = {
  puedeFacturar: true,
  impedimentos: [],
  conceptos: [],
  totalDocumento: 10,
};
const previa = (m: Montaje, cuerpo: object = REVISION) =>
  m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes/revisar` }).flush(cuerpo);

async function abrir(m: Montaje, receptor: object | null = RECEPTOR, preparacion: object = LISTA) {
  estado(m);
  await m.ver();
  boton(m.el, 'Facturar')!.click();
  await m.ver();
  m.ctl.expectOne(`${F}/preparacion`).flush(preparacion);
  m.ctl.expectOne(DOC).flush(VENTA);
  await m.ver();
  if ((preparacion as { lista: boolean }).lista) {
    const r = m.ctl.expectOne(`${F}/receptores/t-1`);
    if (receptor) r.flush(receptor);
    else r.flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await m.ver();
    if (receptor) {
      previa(m);
      await m.ver();
    }
  }
}

async function enviar(m: Montaje): Promise<TestRequest> {
  boton(capa(), 'Facturar')!.click();
  await m.ver();
  return m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes` });
}

const clave = (p: TestRequest) => p.request.headers.get('Idempotency-Key');
const texto = (selector: string) => capa().querySelector(selector)?.textContent ?? '';

describe('Texto del estado en la venta (IT-091)', () => {
  it('los cuatro estados que muestra la venta', () => {
    const e = { documentoId: 'd-1', amparado: true } as const;
    expect(estadoEnLaVenta({ ...e, amparado: false }).texto).toBe('Sin comprobante');
    expect(estadoEnLaVenta({ ...e, tipo: 'global', estado: 'timbrado' }).texto).toBe(
      'En la global',
    );
    expect(estadoEnLaVenta({ ...e, tipo: 'ingreso', estado: 'porConfirmar' }).texto).toBe(
      'En cola',
    );
    expect(estadoEnLaVenta({ ...e, tipo: 'ingreso', estado: 'timbrado' }).texto).toBe('Facturada');
  });
});

describe('Estado en la venta y facturar (IT-091; SPEC-FIS-001 §6.1 punto 17)', () => {
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
  });

  it('con la bandera `fis` apagada no pinta ni pide nada', async () => {
    const m = await montar(TODOS, { banderas: { fis: false } });
    expect(m.el.querySelector('[data-estado-fiscal]')).toBeNull();
    m.ctl.expectNone(`${F}/documentos/d-1`);
  });

  it('sin permisos de FIS no pinta ni pide nada; sin emitir no ofrece facturar', async () => {
    const sin = await montar(['ven.venta.crear']);
    expect(sin.el.querySelector('[data-estado-fiscal]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const solo = await montar(['fis.comprobante.consultar']);
    estado(solo);
    await solo.ver();
    expect(solo.el.textContent).toContain('Sin comprobante');
    expect(boton(solo.el, 'Facturar')).toBeNull();
  });

  it('BR-FIS-002: una venta ya amparada no ofrece facturar, sino ver la factura', async () => {
    const m = await montar();
    estado(m, {
      documentoId: 'd-1',
      amparado: true,
      comprobanteId: 'f-1',
      tipo: 'ingreso',
      estado: 'timbrado',
    });
    await m.ver();
    expect(m.el.textContent).toContain('Facturada');
    expect(boton(m.el, 'Facturar')).toBeNull();
    boton(m.el, 'Ver factura')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/comprobantes/f-1`).flush(TIMBRADO);
    await m.ver();
    expect(texto('[data-uuid]')).toContain(TIMBRADO.uuid);
    expect(await violacionesAxe(capa())).toEqual([]);
    boton(capa(), 'Descargar XML')!.click();
    await m.ver();
    const xml = m.ctl.expectOne(`${F}/comprobantes/f-1/xml`);
    expect(xml.request.responseType).toBe('blob');
    xml.flush(new Blob(['<x/>']));
    // SPEC-FIS-001 §6.1 P2: «Ver factura» también descarga el PDF.
    await m.ver();
    expect(boton(capa(), 'Descargar PDF')).toBeTruthy();
    boton(capa(), 'Descargar PDF')!.click();
    await m.ver();
    const pdf = m.ctl.expectOne(`${F}/comprobantes/f-1/pdf`);
    expect(pdf.request.responseType).toBe('blob');
    pdf.flush(new Blob(['%PDF-']));
  });

  it('AC-FIS-01: factura con el cuerpo exacto, queda en cola y se relee mientras el diálogo está abierto', async () => {
    const m = await montar(TODOS, encendida, rapido as never[]);
    await abrir(m);
    expect(await violacionesAxe(capa())).toEqual([]);
    const p = await enviar(m);
    expect(p.request.body).toEqual({
      comprobanteId: expect.stringMatching(/^[0-9a-f]{8}-[0-9a-f]{4}-7/),
      documentoId: 'd-1',
      usoCfdi: 'U-1',
      versionDocumento: 4,
      versionReceptor: 7,
    });
    expect(clave(p)).toBeTruthy();
    p.flush(COMPROBANTE, { status: 201, statusText: 'Created' });
    await m.ver();
    expect(texto('[data-en-cola]')).toContain('Se timbrará sola; puede seguir vendiendo.');
    await esperar(60);
    m.ctl.expectOne(`${F}/comprobantes/f-1`).flush(TIMBRADO);
    await m.ver();
    expect(texto('[data-estado-comprobante]')).toContain('Timbrada');
    await esperar(60);
    m.ctl.expectNone(`${F}/comprobantes/f-1`);
  });

  it('respuesta perdida de algo que sí se guardó: se congela, repite igual y recupera con GET', async () => {
    const m = await montar();
    await abrir(m);
    const primero = await enviar(m);
    primero.error(new ProgressEvent('error'), { status: 0 });
    await m.ver();
    expect(texto('[data-sin-respuesta]')).toContain('No cambie los datos');
    expect(campoPorEtiqueta(capa(), 'Uso del CFDI')).toBeNull();
    boton(capa(), 'Repetir el mismo envío')!.click();
    await m.ver();
    const segundo = m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes` });
    expect(segundo.request.body).toEqual(primero.request.body);
    expect(clave(segundo)).toBe(clave(primero));
    segundo.flush({}, { status: 500, statusText: 'x' });
    await m.ver();
    boton(capa(), 'Consultar si quedó registrada')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/comprobantes/${primero.request.body.comprobanteId}`).flush(COMPROBANTE);
    await m.ver();
    expect(texto('[data-estado-comprobante]')).toContain('En cola');
  });

  it('ya facturada (200 yaExistia): muestra la existente', async () => {
    const m = await montar();
    await abrir(m);
    (await enviar(m)).flush({ yaExistia: true, comprobante: TIMBRADO });
    await m.ver();
    expect(texto('[data-ya-facturada]')).toContain('no se generó otro');
  });

  it('empate de forma de pago: pide elegir y reenvía con la forma y otra clave', async () => {
    const m = await montar();
    await abrir(m);
    const primero = await enviar(m);
    primero.flush(
      { codigo: 'fis.forma_pago.requerida', opciones: ['P-1', 'P-2'] },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    await responderZona(m, 'Pacific/Kiritimati');
    const formas = m.ctl.expectOne((r) => r.url === `${F}/catalogos/c_FormaPago`);
    // Kiritimati es UTC+14 todo el año.
    expect(formas.request.params.get('vigenteEn')).toBe(
      new Date(Date.now() + 14 * 3_600_000).toISOString().slice(0, 10),
    );
    formas.flush({ datos: [{ clave: 'P-2', descripcion: 'Forma ficticia dos' }], total: 1 });
    await m.ver();
    expect(texto('[data-formas]')).toContain('Forma ficticia dos');
    (capa().querySelector('input[value="P-2"]') as HTMLInputElement).click();
    await esperar(10);
    const otra = m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes/revisar` });
    expect(otra.request.body).toEqual({ documentoId: 'd-1', usoCfdi: 'U-1', formaPago: 'P-2' });
    otra.flush(REVISION);
    await m.ver();
    const segundo = await enviar(m);
    expect(segundo.request.body.formaPago).toBe('P-2');
    expect(clave(segundo)).not.toBe(clave(primero));
    segundo.flush(COMPROBANTE, { status: 201, statusText: 'x' });
  });

  it('BR-FIS-005: lista lo que falta por línea y por forma', async () => {
    const m = await montar();
    await abrir(m);
    (await enviar(m)).flush(
      {
        codigo: 'BR-FIS-005',
        lineas: [
          { linea: 2, codigo: 'COD-002', faltan: ['claveProducto', 'claveUnidad'] },
          { origen: 'saldoFavor', forma: '' },
        ],
      },
      { status: 422, statusText: 'x' },
    );
    await m.ver();
    expect(texto('[data-error]')).toContain('BR-FIS-005');
    expect(texto('[data-detalles]')).toContain(
      'Línea 2 (COD-002): falta clave de producto o servicio, clave de unidad.',
    );
    expect(texto('[data-detalles]')).toContain('saldo a favor');
  });

  it('BR-FIS-001: sin datos fiscales no se bloquea la venta; se capturan o va a la global', async () => {
    const m = await montar();
    await abrir(m, null);
    expect(texto('[data-sin-datos]')).toContain('factura global');
    expect(boton(capa(), 'Irá a la global')).not.toBeNull();
    expect(boton(capa(), 'Capturar datos fiscales')).not.toBeNull();
    expect(boton(capa(), 'Facturar')).toBeNull();
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('BR-FIS-001 (DEC-209): una fila guardada que el servidor no cuenta deja la venta sin datos y capturar explica por qué no se guarda', async () => {
    const m = await montar();
    estado(m);
    await m.ver();
    boton(m.el, 'Facturar')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush(VENTA);
    await m.ver();
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
    await m.ver();
    previa(m, {
      ...REVISION,
      puedeFacturar: false,
      impedimentos: [{ codigo: 'BR-FIS-001', mensaje: 'Sin datos fiscales válidos.' }],
    });
    await m.ver();
    expect(texto('[data-sin-datos]')).toContain('factura global');
    expect(capa().querySelector('[data-receptor]')).toBeNull();
    expect(boton(capa(), 'Facturar')).toBeNull();
    expect(MENSAJES_FIS['fis.receptor.publico_en_general']).toContain('público en general');
  });

  it('falta preparación: dice qué falta y quién lo resuelve', async () => {
    const m = await montar();
    await abrir(m, null, {
      ...LISTA,
      lista: false,
      faltantes: [{ codigo: 'catalogos', mensaje: 'Faltan los catálogos.' }],
    });
    expect(texto('[data-faltantes]')).toContain('Quien instala la sucursal');
    expect(boton(capa(), 'Facturar')).toBeNull();
  });

  it('rechazada: el motivo en palabras y «Corregir datos» empieza otra factura', async () => {
    const m = await montar();
    await abrir(m);
    const primero = await enviar(m);
    primero.flush(
      {
        ...COMPROBANTE,
        estado: 'rechazado',
        rechazo: { codigo: 'X-1', mensaje: 'Dato ficticio no válido.', queHacer: 'Corríjalo.' },
      },
      { status: 201, statusText: 'x' },
    );
    await m.ver();
    expect(texto('[data-rechazo]')).toContain('Dato ficticio no válido.');
    boton(capa(), 'Corregir datos')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush(VENTA);
    await m.ver();
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
    await m.ver();
    previa(m);
    await m.ver();
    const segundo = await enviar(m);
    expect(segundo.request.body.comprobanteId).not.toBe(primero.request.body.comprobanteId);
    segundo.flush(COMPROBANTE, { status: 201, statusText: 'x' });
  });

  it('409 de versión: no se reenvía; se vuelve a leer y la persona decide', async () => {
    const m = await montar();
    await abrir(m);
    (await enviar(m)).flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.ver();
    m.ctl.expectNone({ method: 'POST', url: `${F}/comprobantes` });
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush({ ...VENTA, version: 5 });
    await m.ver();
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
    await m.ver();
    previa(m);
    await m.ver();
    expect(texto('[data-error]')).toContain('cambiaron');
    const p = await enviar(m);
    expect(p.request.body.versionDocumento).toBe(5);
    p.flush(COMPROBANTE, { status: 201, statusText: 'x' });
  });

  it('punto 17: la vista previa muestra conceptos e impedimentos antes de facturar', async () => {
    const m = await montar();
    estado(m);
    await m.ver();
    boton(m.el, 'Facturar')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush(VENTA);
    await m.ver();
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
    await m.ver();
    previa(m, {
      ...REVISION,
      puedeFacturar: false,
      impedimentos: [
        {
          codigo: 'BR-FIS-005',
          mensaje: 'Faltan claves.',
          lineas: [{ linea: 1, codigo: 'P-1', faltan: ['claveUnidad'] }],
        },
      ],
      conceptos: [
        {
          numero: 1,
          claveProdServ: 'CLAVE-X',
          claveUnidad: 'U-X',
          cantidad: 1,
          descripcion: 'Pieza inventada',
          valorUnitario: 10,
          importe: 10,
          descuento: 0,
        },
      ],
    });
    await m.ver();
    expect(texto('[data-vista-previa]')).toContain('Pieza inventada');
    expect(texto('[data-impedimentos]')).toContain('clave de unidad');
    m.ctl.expectNone({ method: 'POST', url: `${F}/comprobantes` });
  });

  const REVISAR = { method: 'POST', url: `${F}/comprobantes/revisar` };
  const corta = [
    { provide: INTERVALOS_FISCALES, useValue: { dialogo: 60_000, lista: 60_000, vistaPrevia: 20 } },
  ] as never[];

  it('IT-148: al cambiar el uso se retira la vista previa y se pide otra tras la pausa; vale la última', async () => {
    const m = await montar(TODOS, encendida, corta);
    await abrir(m);
    expect(capa().querySelector('[data-vista-previa]')).not.toBeNull();
    simularReloj();
    escribir(campoPorEtiqueta(capa(), 'Uso del CFDI'), 'U-');
    pintar();
    expect(capa().querySelector('[data-vista-previa]')).toBeNull();
    vi.advanceTimersByTime(19);
    m.ctl.expectNone(REVISAR);
    vi.advanceTimersByTime(1);
    const vieja = m.ctl.expectOne(REVISAR);
    escribir(campoPorEtiqueta(capa(), 'Uso del CFDI'), 'U-9');
    vi.advanceTimersByTime(20);
    vi.useRealTimers();
    const nueva = m.ctl.expectOne(REVISAR);
    expect(nueva.request.body).toEqual({ documentoId: 'd-1', usoCfdi: 'U-9' });
    nueva.flush({ ...REVISION, impedimentos: [{ codigo: 'x', mensaje: 'Respuesta nueva.' }] });
    await m.ver();
    vieja.flush({ ...REVISION, impedimentos: [{ codigo: 'x', mensaje: 'Respuesta vieja.' }] });
    await m.ver();
    expect(texto('[data-impedimentos]')).toContain('Respuesta nueva.');
    expect(texto('[data-impedimentos]')).not.toContain('Respuesta vieja.');
    TestBed.inject(SuperposicionServicio).cerrarTodo();
  });

  it('IT-148: facturar dentro de la pausa y ser rechazado después repide la vista previa', async () => {
    const m = await montar();
    await abrir(m);
    // La pausa por omisión vence con el envío en curso, sin depender de lo que tarde la máquina.
    simularReloj();
    escribir(campoPorEtiqueta(capa(), 'Uso del CFDI'), 'U-9');
    pintar();
    boton(capa(), 'Facturar')!.click();
    vi.advanceTimersByTime(450);
    vi.useRealTimers();
    await m.ver();
    const envio = m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes` });
    m.ctl.expectNone(REVISAR);
    envio.flush({ codigo: 'x' }, { status: 422, statusText: 'x' });
    await m.ver();
    const p = m.ctl.expectOne(REVISAR);
    expect(p.request.body).toEqual({ documentoId: 'd-1', usoCfdi: 'U-9' });
    p.flush(REVISION);
    await m.ver();
    expect(capa().querySelector('[data-vista-previa]')).not.toBeNull();
    TestBed.inject(SuperposicionServicio).cerrarTodo();
  });

  it('IT-148: una vista previa vieja que esperaba el catálogo no pisa la nueva', async () => {
    const m = await montar(TODOS, encendida, corta);
    await abrir(m);
    escribir(campoPorEtiqueta(capa(), 'Uso del CFDI'), 'U-');
    await esperar(40);
    m.ctl.expectOne(REVISAR).flush({
      ...REVISION,
      impedimentos: [
        { codigo: 'fis.forma_pago.requerida', mensaje: 'x', opciones: ['P-1', 'P-2'] },
        { codigo: 'y', mensaje: 'Respuesta vieja.' },
      ],
    });
    await m.ver();
    await responderZona(m);
    const catalogo = m.ctl.expectOne((r) => r.url === `${F}/catalogos/c_FormaPago`);
    escribir(campoPorEtiqueta(capa(), 'Uso del CFDI'), 'U-9');
    await esperar(40);
    m.ctl
      .expectOne(REVISAR)
      .flush({ ...REVISION, impedimentos: [{ codigo: 'z', mensaje: 'Respuesta nueva.' }] });
    await m.ver();
    catalogo.flush({ datos: [], total: 0 });
    await m.ver();
    expect(texto('[data-impedimentos]')).toContain('Respuesta nueva.');
    expect(texto('[data-impedimentos]')).not.toContain('Respuesta vieja.');
    TestBed.inject(SuperposicionServicio).cerrarTodo();
  });

  async function corregirDatos(m: Montaje, usoNuevo: string) {
    boton(capa(), 'Editar datos fiscales')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
    await m.ver();
    boton(capa(), 'Guardar datos fiscales')!.click();
    await m.ver();
    const guardado = { ...RECEPTOR, usoHabitual: usoNuevo, version: 8 };
    m.ctl.expectOne({ method: 'PUT', url: `${F}/receptores/t-1` }).flush(guardado);
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush(VENTA);
    await m.ver();
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(guardado);
    await m.ver();
    return m.ctl.expectOne(REVISAR);
  }

  it('IT-148: al guardar los datos fiscales la vista previa usa el nuevo uso habitual', async () => {
    const m = await montar();
    await abrir(m);
    const p = await corregirDatos(m, 'U-2');
    expect(p.request.body).toEqual({ documentoId: 'd-1', usoCfdi: 'U-2' });
    p.flush(REVISION);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
  });

  it('IT-148: el uso elegido a mano se conserva al guardar los datos fiscales', async () => {
    const m = await montar(TODOS, encendida, corta);
    await abrir(m);
    escribir(campoPorEtiqueta(capa(), 'Uso del CFDI'), 'U-9');
    await esperar(40);
    previa(m);
    await m.ver();
    const p = await corregirDatos(m, 'U-2');
    expect(p.request.body.usoCfdi).toBe('U-9');
    p.flush(REVISION);
    TestBed.inject(SuperposicionServicio).cerrarTodo();
  });

  it('el uso del CFDI vacío no deja facturar', async () => {
    const m = await montar();
    await abrir(m);
    escribir(campoPorEtiqueta(capa(), 'Uso del CFDI'), '');
    boton(capa(), 'Facturar')!.click();
    await m.ver();
    m.ctl.expectNone({ method: 'POST', url: `${F}/comprobantes` });
    expect(capa().textContent).toContain('Elija el uso del CFDI.');
    TestBed.inject(SuperposicionServicio).cerrarTodo();
  });
});

describe('Lista de facturas (IT-091)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function lista(p: readonly string[] = TODOS) {
    const ctl = configurar([], encendida);
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Facturas);
    await asentar(f);
    return { ctl, f, el: f.nativeElement as HTMLElement };
  }

  it('lista con insignia con texto, «Requiere atención» arriba y filtros exactos', async () => {
    const { ctl, f, el } = await lista();
    const peticiones = ctl.match((r) => r.url === `${F}/comprobantes`);
    expect(peticiones.map((r) => r.request.params.toString()).sort()).toEqual([
      'pagina=1&tamano=1&requiereAtencion=true',
      'pagina=1&tamano=50',
    ]);
    for (const r of peticiones) {
      const una = r.request.params.get('tamano') === '1';
      r.flush({ datos: [TIMBRADO], total: una ? 2 : 1 });
    }
    await asentar(f);
    expect(el.querySelector('[data-aviso-atencion]')?.textContent).toContain('2');
    expect(el.textContent).toContain('Timbrada');
    expect(await violacionesAxe(el)).toEqual([]);
    escribir(campoPorEtiqueta(el, 'Folio, venta'), 'V-001');
    await asentar(f);
    const filtrada = ctl.expectOne((r) => r.url === `${F}/comprobantes`);
    expect(filtrada.request.params.toString()).toBe('pagina=1&tamano=50&q=V-001');
    filtrada.flush({ datos: [], total: 0 });
    await asentar(f);
    expect(el.textContent).toContain('Sin resultados con esos filtros');
  });

  it('un error se dice como error; sin permiso no se pide nada', async () => {
    const { ctl, f, el } = await lista();
    for (const r of ctl.match((r) => r.url === `${F}/comprobantes`))
      r.flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const sin = await lista(['fis.factura.emitir']);
    sin.ctl.expectNone((r) => r.url === `${F}/comprobantes`);
    expect(sin.el.textContent).toContain('No tiene permiso para consultar las facturas');
  });

  it('la ruta /ventas/facturas solo existe con la bandera `fis`', async () => {
    for (const fis of [true, false]) {
      TestBed.resetTestingModule();
      const ctl = configurar(routes, { banderas: { venPos: true, fis } });
      await conSesion(ctl, permisos('ven.venta.crear', 'fis.comprobante.consultar'));
      const h = await RouterTestingHarness.create();
      await h.navigateByUrl('/ventas/facturas');
      for (let i = 0; i < 4; i++) {
        await asentar(h.fixture);
        await esperar(0);
      }
      ctl.match(() => true);
      const el = h.fixture.nativeElement as HTMLElement;
      expect(el.querySelector('app-facturas') !== null).toBe(fis);
      if (!fis) expect(TestBed.inject(Router).url).toBe('/ventas/documentos');
      limpiar();
    }
  });

  it('la ruta /ventas/facturas exige fis.comprobante.consultar', async () => {
    TestBed.resetTestingModule();
    const ctl = configurar(routes, { banderas: { venPos: true, fis: true } });
    await conSesion(ctl, permisos('ven.venta.crear', 'fis.factura.emitir'));
    const h = await RouterTestingHarness.create();
    await h.navigateByUrl('/ventas/facturas');
    for (let i = 0; i < 4; i++) {
      await asentar(h.fixture);
      await esperar(0);
    }
    ctl.match(() => true);
    expect((h.fixture.nativeElement as HTMLElement).querySelector('app-facturas')).toBeNull();
    expect(TestBed.inject(Router).url).toBe('/ventas/documentos');
    limpiar();
  });
});

describe('Facturar a quien la pide (IT-183; SPEC-FIS-001 F15, D-06)', () => {
  afterEach(limpiar);

  const CON_TERCEROS = [...TODOS, 'ter.tercero.consultar'];
  const TERCEROS = `${API}/ter/terceros`;
  const PUBLICO = { id: 't-1', nombre: 'Público en general', esPublicoGeneral: true };
  const ELEGIDO = {
    id: 't-9',
    nombre: 'Quien la pide ficticio',
    identificadorFiscal: 'CCC010101CCA',
    estado: 'activo',
    esPublicoGeneral: false,
  };
  const SUS_DATOS = {
    ...RECEPTOR,
    terceroId: 't-9',
    rfc: 'CCC010101CCA',
    nombre: 'QUIEN LA PIDE FICTICIO',
    usoHabitual: 'U-9',
    version: 3,
  };

  /** Hasta que el diálogo sabe quién es el cliente de la venta. */
  async function abrirVenta(m: Montaje, cliente: object) {
    estado(m);
    await m.ver();
    boton(m.el, 'Facturar')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush(VENTA);
    await m.ver();
    m.ctl.expectOne(`${TERCEROS}/t-1`).flush(cliente);
    await m.ver();
  }

  async function buscarYElegir(m: Montaje) {
    escribir(campoPorEtiqueta(capa(), 'Buscar a quien pide la factura'), 'ficticio');
    await m.ver();
    campoPorEtiqueta(capa(), 'Buscar a quien pide la factura')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }),
    );
    await m.ver();
    const busqueda = m.ctl.expectOne((r) => r.url === TERCEROS);
    expect(busqueda.request.params.get('q')).toBe('ficticio');
    busqueda.flush({ datos: [PUBLICO, ELEGIDO], pagina: 1, tamano: 20, total: 2 });
    await m.ver();
    const ofrecidos = capa().querySelectorAll('[data-receptores] li');
    expect(ofrecidos.length).toBe(1);
    (
      capa().querySelector('[aria-label="Facturar a Quien la pide ficticio"]') as HTMLElement
    ).click();
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush(VENTA);
    await m.ver();
    m.ctl.expectOne(`${TERCEROS}/t-1`).flush(PUBLICO);
    await m.ver();
  }

  it('venta al público: no lee datos del público; elige a quién, revisa y factura con sus datos y su versión', async () => {
    const m = await montar(CON_TERCEROS);
    await abrirVenta(m, PUBLICO);
    m.ctl.expectNone(`${F}/receptores/t-1`);
    expect(texto('[data-publico]')).toContain('Elija a quién se factura');
    expect(boton(capa(), 'Capturar datos fiscales')).toBeNull();
    expect(await violacionesAxe(capa())).toEqual([]);

    await buscarYElegir(m);
    m.ctl.expectOne(`${F}/receptores/t-9`).flush(SUS_DATOS);
    await m.ver();
    const revision = m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes/revisar` });
    expect(revision.request.body).toEqual({
      documentoId: 'd-1',
      receptorTerceroId: 't-9',
      usoCfdi: 'U-9',
    });
    revision.flush(REVISION);
    await m.ver();
    expect(texto('[data-elegido]')).toContain('Quien la pide ficticio');
    expect(texto('[data-receptor]')).toContain('CCC010101CCA');
    expect(document.activeElement?.hasAttribute('data-cambiar-receptor')).toBe(true);
    expect(await violacionesAxe(capa())).toEqual([]);

    const p = await enviar(m);
    expect(p.request.body).toEqual({
      comprobanteId: expect.any(String),
      documentoId: 'd-1',
      receptorTerceroId: 't-9',
      usoCfdi: 'U-9',
      versionDocumento: 4,
      versionReceptor: 3,
    });
    p.error(new ProgressEvent('error'), { status: 0 });
    await m.ver();
    expect(capa().querySelector('[data-cambiar-receptor]')).toBeNull();
    boton(capa(), 'Repetir el mismo envío')!.click();
    await m.ver();
    const otra = m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes` });
    expect(otra.request.body).toEqual(p.request.body);
    expect(clave(otra)).toBe(clave(p));
    otra.flush(COMPROBANTE, { status: 201, statusText: 'x' });
  });

  it('quien la pide sin datos fiscales: se capturan los suyos; se puede cambiar de receptor', async () => {
    const m = await montar(CON_TERCEROS);
    await abrirVenta(m, PUBLICO);
    await buscarYElegir(m);
    m.ctl
      .expectOne(`${F}/receptores/t-9`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await m.ver();
    expect(texto('[data-sin-datos]')).toContain('sin datos fiscales irá a la factura global');
    expect(boton(capa(), 'Facturar')).toBeNull();
    boton(capa(), 'Cambiar receptor')!.click();
    await m.ver();
    expect(capa().querySelector('[data-publico]')).not.toBeNull();
    expect(capa().querySelector('[data-sin-datos]')).toBeNull();
    await buscarYElegir(m);
    m.ctl
      .expectOne(`${F}/receptores/t-9`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await m.ver();
    boton(capa(), 'Capturar datos fiscales')!.click();
    await m.ver();
    m.ctl
      .expectOne(`${F}/receptores/t-9`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
  });

  it('venta a un cliente nominal: no ofrece elegir ni manda receptorTerceroId', async () => {
    const m = await montar(CON_TERCEROS);
    await abrirVenta(m, { id: 't-1', nombre: 'Cliente ficticio', esPublicoGeneral: false });
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
    await m.ver();
    const revision = m.ctl.expectOne({ method: 'POST', url: `${F}/comprobantes/revisar` });
    expect(revision.request.body).toEqual({ documentoId: 'd-1', usoCfdi: 'U-1' });
    revision.flush(REVISION);
    await m.ver();
    expect(capa().querySelector('app-elegir-receptor')).toBeNull();
    const p = await enviar(m);
    expect('receptorTerceroId' in p.request.body).toBe(false);
  });

  it('si no se puede saber quién es el cliente, no sigue: ofrece reintentar', async () => {
    const m = await montar(CON_TERCEROS);
    estado(m);
    await m.ver();
    boton(m.el, 'Facturar')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/preparacion`).flush(LISTA);
    m.ctl.expectOne(DOC).flush(VENTA);
    await m.ver();
    m.ctl.expectOne(`${TERCEROS}/t-1`).flush({}, { status: 500, statusText: 'x' });
    await m.ver();
    expect(capa().querySelector('[data-error-carga]')).not.toBeNull();
    m.ctl.expectNone(`${F}/receptores/t-1`);
  });
});

// A las 10:30 UTC del 10 de marzo el aparato está en el 10; Kiritimati ya en el 11 y Pago Pago todavía en el 9.
describe('BR-CORE-007: el catálogo SAT se consulta con el hoy de la sucursal (IT-565)', () => {
  const ahora = new Date('2026-03-10T10:30:00Z');

  it('usa el día de la zona de la sucursal, en ambos sentidos', () => {
    expect(hoy('Pacific/Kiritimati', ahora)).toBe('2026-03-11');
    expect(hoy('Pacific/Pago_Pago', ahora)).toBe('2026-03-09');
  });

  it('sin zona conserva el del aparato: solo filtra la búsqueda', () => {
    expect(hoy(undefined, new Date(2026, 2, 10, 12))).toBe('2026-03-10');
  });
});

// IT-571: la búsqueda de claves espera la zona de la sucursal antes de consultar el catálogo.
describe('IT-571: la búsqueda de claves espera la zona de la sucursal', () => {
  // 09:00 UTC del 13 de diciembre: en Pago Pago ya es el 12; en el aparato (México o UTC) sigue el 13.
  const AHORA = new Date('2026-12-13T09:00:00Z');
  const CONTEXTO = (r: { url: string }) => r.url.endsWith('/core/sesiones/contexto');
  // Función: la URL sin parámetros (el texto y «vigenteEn» van en la query).
  const CATALOGO = (r: { url: string }) => r.url === `${F}/catalogos/c_UsoCFDI`;
  const botonConTexto = (nombre: string) =>
    [...capa().querySelectorAll('button')].find((b) => b.textContent?.trim() === nombre) as
      HTMLButtonElement | undefined;

  afterEach(() => {
    vi.useRealTimers();
    limpiar();
  });

  async function buscarUsoHabitual(m: Montaje, termino: string) {
    await abrir(m);
    boton(capa(), 'Editar datos fiscales')!.click();
    await m.ver();
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(RECEPTOR);
    await m.ver();
    capa()
      .querySelector<HTMLButtonElement>(
        'button[aria-label="Buscar en el catálogo: Uso del CFDI habitual (opcional)"]',
      )!
      .click();
    await m.ver();
    escribir(
      campoPorEtiqueta(capa(), 'Texto a buscar (Uso del CFDI habitual (opcional))'),
      termino,
    );
    botonConTexto('Consultar')!.click();
    await m.ver();
  }

  it('AC-IT-571: no consulta el catálogo antes de conocer la zona; luego usa el día de la sucursal', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(AHORA);
    const m = await montar();
    await buscarUsoHabitual(m, 'G');
    await esperar(10);
    m.ctl.expectNone(CATALOGO);
    m.ctl.expectOne(CONTEXTO).flush({
      empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
      sucursal: { id: 's-1', codigo: 'CEN', nombre: 'Centro', zonaHoraria: 'Pacific/Pago_Pago' },
    });
    await m.ver();
    await esperar(10);
    const r = m.ctl.expectOne(CATALOGO);
    // Precondición: el aparato da otro día, así la prueba distingue ambos casos.
    expect(hoy(undefined, AHORA)).not.toBe('2026-12-12');
    expect(r.request.params.get('vigenteEn')).toBe('2026-12-12');
    r.flush({ datos: [], total: 0 });
    await m.ver();
  });

  it('AC-IT-571: si el contexto falla se mantiene el día del aparato', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(AHORA);
    const m = await montar();
    await buscarUsoHabitual(m, 'G');
    m.ctl.expectOne(CONTEXTO).flush({}, { status: 500, statusText: 'x' });
    await m.ver();
    await esperar(10);
    const r = m.ctl.expectOne(CATALOGO);
    expect(r.request.params.get('vigenteEn')).toBe(hoy(undefined, AHORA));
    r.flush({ datos: [], total: 0 });
    await m.ver();
  });
});

describe('Textos de FIS en usted (IT-1288)', () => {
  it('los mensajes de errores fiscales hablan de usted', () => {
    expect(MENSAJES_FIS['fis.texto.no_valido']).toBe(
      'Un texto de la venta o del cliente no se puede poner en la factura. Revíselo.',
    );
    expect(MENSAJES_FIS['fis.comprobante.con_relacionados']).toBe(
      'El comprobante tiene notas de crédito vivas relacionadas. Cancélelas antes, en orden.',
    );
    expect(MENSAJES_FIS['fis.comprobante.no_descargado']).toBe(
      'No se pudo descargar el XML de ese folio fiscal. Verifique el folio o intente más tarde.',
    );
    expect(MENSAJES_FIS['fis.emisor.incompleto']).toBe(
      'Primero capture el emisor: RFC, nombre y régimen fiscal.',
    );
    expect(MENSAJES_FIS['fis.receptor.publico_en_general']).toContain(
      'elija o dé de alta a quien pide la factura',
    );
    expect(MENSAJES_FIS['fis.nota_credito.en_espera']).toContain(
      'intente de nuevo cuando se cumpla lo que falta',
    );
  });
});
