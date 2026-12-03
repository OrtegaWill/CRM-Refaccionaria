import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { CotizacionesServicio } from '../ventas/cotizaciones.servicio';
import type { Cotizacion, CotizacionPreparada } from '../ventas/cotizaciones.tipos';
import { ComprasServicio } from './compras.servicio';
import type { Compra, CostoHistorial, Devolucion, Recepcion } from './compras.tipos';

/**
 * Contraste de los tipos con el servidor real (IT-052, alcance 1). Cada literal se copió, sin tocar, de la respuesta que dio el
 * servidor de compras y de cotizaciones del recorrido (`herramientas/recorrido`) con datos inventados. El `satisfies` falla al
 * compilar si el tipo de la pantalla no admite un campo que el servidor sí manda; las pruebas comprueban lo que la pantalla lee.
 */
const COMPRA = {
  id: '289d51c4-3892-407f-bc46-9626897a6a26',
  folio: 'S1O-000001',
  estado: 'registrada',
  proveedor: {
    id: '01a23af3-edda-77e1-b510-2c8943633db8',
    nombre: 'Refacciones Ficticias SA',
  },
  documentoProveedor: 'F-100',
  fechaDocumento: null,
  almacenId: null,
  observaciones: null,
  moneda: 'MXN',
  lineas: [
    {
      id: '92fb4f71-6127-4560-9980-0eb29e32f6d4',
      conceptoId: '01a23af3-ebe3-7464-96d9-bc12f2122899',
      codigo: 'BAL-001',
      nombre: 'Balata delantera de prueba',
      unidad: {
        id: '01a23af3-ea72-74dc-b485-4362f0cd5b7f',
        clave: 'PZA',
        nombre: 'Pieza',
      },
      cantidad: 10,
      recibida: 0,
      danada: 0,
      pendiente: 10,
      costoUnitario: 47.31,
      importe: 473.1,
      productoProveedorId: null,
    },
  ],
  importeTotal: 473.1,
  version: 1,
  creadoPor: {
    id: '01a23af3-ada9-7461-85c5-cedc208a0aeb',
    nombre: 'Administrador de prueba',
  },
  creadoEn: '2026-12-03T08:09:54.569+00:00',
} satisfies Compra;

const RECEPCION = {
  id: '6d415d61-7b07-4b33-9a9c-0a869052b664',
  folio: 'S1R-000001',
  compraId: '289d51c4-3892-407f-bc46-9626897a6a26',
  compraFolio: 'S1O-000001',
  estadoCompra: 'parcial',
  tipo: 'recepcion',
  almacenId: '01a23af3-eb49-72d1-a70a-a0dd6c92e61d',
  observaciones: null,
  lineas: [
    {
      recepcionLineaId: '7f811d00-3443-43b0-861a-2c09df2e82ce',
      compraLineaId: '92fb4f71-6127-4560-9980-0eb29e32f6d4',
      conceptoId: '01a23af3-ebe3-7464-96d9-bc12f2122899',
      codigo: 'BAL-001',
      nombre: 'Balata delantera de prueba',
      cantidadRecibida: 6,
      cantidadDanada: 1,
      recibidaAcumulada: 6,
      pendiente: 4,
      exceso: 0,
      movimientoId: '01a23af3-ef61-75f4-b949-9ddb1a3d6001',
      movimientoDanadosId: null,
      costoPromedioResultante: 40.7832,
      costoUnitario: 47.31,
    },
  ],
  correcciones: [],
  devoluciones: [],
  creadoPor: {
    id: '01a23af3-ada9-7461-85c5-cedc208a0aeb',
    nombre: 'Administrador de prueba',
  },
  creadoEn: '2026-12-03T08:09:54.79+00:00',
  version: 2,
} satisfies Recepcion;

const DEVOLUCION = {
  id: 'bfb4d20a-7b40-4eed-9693-310469e47049',
  folio: 'S1E-000001',
  recepcionId: '6d415d61-7b07-4b33-9a9c-0a869052b664',
  recepcionFolio: 'S1R-000001',
  compraId: '289d51c4-3892-407f-bc46-9626897a6a26',
  proveedor: {
    id: '01a23af3-edda-77e1-b510-2c8943633db8',
    nombre: 'Refacciones Ficticias SA',
  },
  lineas: [
    {
      devolucionLineaId: '62257d23-5df4-4b4a-bea3-977fe7da16be',
      recepcionLineaId: '7f811d00-3443-43b0-861a-2c09df2e82ce',
      cantidad: 2,
      movimientoId: '01a23af3-f135-744b-84c7-278901a0a597',
      costoUnitario: 40.7832,
      importeAFavor: 94.62,
    },
  ],
  importeAFavor: 94.62,
  creadoPor: {
    id: '01a23af3-ada9-7461-85c5-cedc208a0aeb',
    nombre: 'Administrador de prueba',
  },
  creadoEn: '2026-12-03T08:09:55.258+00:00',
} satisfies Devolucion;

const COSTO = {
  id: '01a23af3-ef69-70f6-a8bb-f23bf9301875',
  proveedor: {
    id: '01a23af3-edda-77e1-b510-2c8943633db8',
    nombre: 'Refacciones Ficticias SA',
  },
  conceptoId: '01a23af3-ebe3-7464-96d9-bc12f2122899',
  codigo: 'BAL-001',
  nombre: 'Balata delantera de prueba',
  costoUnitario: 47.31,
  recepcion: {
    id: '6d415d61-7b07-4b33-9a9c-0a869052b664',
    folio: 'S1R-000001',
    compraId: '289d51c4-3892-407f-bc46-9626897a6a26',
  },
  fecha: '2026-12-03T08:09:54.79+00:00',
  corregido: false,
} satisfies CostoHistorial;

const COTIZACION = {
  id: '577c9daf-a44d-44a3-b2f1-a6ddfbade280',
  folio: 'S1C-000001',
  estado: 'abierta',
  cliente: {
    id: '01a23af3-ed48-7312-96fc-b511d90a6ef9',
    nombre: 'Transportes Ficticios SA',
  },
  unidadId: null,
  vigenteHasta: '2026-12-18',
  moneda: 'MXN',
  preciosConImpuesto: true,
  subtotal: 400,
  descuentoTotal: 0,
  impuestos: 64,
  total: 464,
  lineas: [
    {
      id: '2d11733e-d810-4886-a0e9-b7b15e0d27ca',
      conceptoId: '01a23af3-ebe3-7464-96d9-bc12f2122899',
      tipo: 'producto',
      codigo: 'BAL-001',
      descripcion: 'Balata delantera de prueba',
      unidad: {
        clave: 'PZA',
        nombre: 'Pieza',
      },
      cantidad: 4,
      cantidadConvertida: 0,
      pendiente: 4,
      listaPrecioId: '01a23af3-eadf-76ae-8bab-c8e401c5523b',
      precioLista: 116,
      descuento: {
        tipo: 'ninguno',
        porcentaje: 0,
        monto: 0,
      },
      precioAplicado: 116,
      base: 400,
      impuestos: [
        {
          clave: 'IVA16',
          nombre: 'IVA 16 %',
          tasa: 16,
          monto: 64,
        },
      ],
      importe: 464,
      autorizaciones: [],
    },
  ],
  conversiones: [],
  perdida: null,
  observaciones: null,
  creadaPor: {
    id: '01a23af3-ada9-7461-85c5-cedc208a0aeb',
    nombre: 'Administrador de prueba',
  },
  creadaEn: '2026-12-03T08:09:55.731+00:00',
  version: 1,
} satisfies Cotizacion;

const PREPARADA = {
  cotizacionId: '577c9daf-a44d-44a3-b2f1-a6ddfbade280',
  folio: 'S1C-000001',
  vigenteHasta: '2026-12-18',
  venta: {
    clienteId: '01a23af3-ed48-7312-96fc-b511d90a6ef9',
    cotizacionId: '577c9daf-a44d-44a3-b2f1-a6ddfbade280',
    lineas: [
      {
        conceptoId: '01a23af3-ebe3-7464-96d9-bc12f2122899',
        cantidad: 1,
        cotizacionLineaId: '2d11733e-d810-4886-a0e9-b7b15e0d27ca',
      },
    ],
  },
  calculo: {
    fechaOperacion: '2026-12-03T08:09:55.87+00:00',
    moneda: 'MXN',
    preciosConImpuesto: true,
    lineas: [
      {
        lineaId: '01a23af3-f397-734d-86ca-51e89abf9f2b',
        conceptoId: '01a23af3-ebe3-7464-96d9-bc12f2122899',
        tipo: 'producto',
        codigo: 'BAL-001',
        nombre: 'Balata delantera de prueba',
        unidad: {
          clave: 'PZA',
          nombre: 'Pieza',
        },
        cantidad: 1,
        listaPrecioId: '01a23af3-eadf-76ae-8bab-c8e401c5523b',
        precioLista: 116,
        descuentos: [],
        descuento: {
          tipo: 'ninguno',
          porcentaje: 0,
          monto: 0,
        },
        precioAplicado: 116,
        importeBruto: 116,
        base: 100,
        impuestos: [
          {
            clave: 'IVA16',
            nombre: 'IVA 16 %',
            tasa: 16,
            monto: 16,
          },
        ],
        importe: 116,
        existencia: {
          almacenId: '01a23af3-eb49-72d1-a70a-a0dd6c92e61d',
          disponible: 54,
        },
        requiereAutorizacion: [],
        advertencias: [],
      },
    ],
    totales: {
      subtotal: 100,
      descuentoTotal: 0,
      impuestos: 16,
      total: 116,
    },
  },
  advertencias: [],
} satisfies CotizacionPreparada;

/** El 422 de tope de devolución (BR-COM-003): `lineas` va al nivel del error. */
const TOPE = {
  tipo: 'regla-negocio',
  codigo: 'BR-COM-003',
  mensaje:
    'No se puede devolver ni corregir más de lo recibido menos lo ya corregido y devuelto (BR-COM-003).',
  detalle: [],
  correlacion: '01a23af3f17872b5b9d02e01872c6a82',
  lineas: [
    {
      recepcionLineaId: '7f811d00-3443-43b0-861a-2c09df2e82ce',
      recibida: 6,
      devuelta: 2,
      devolvible: 4,
    },
  ],
};

describe('Contraste con el servidor real: compras (IT-052)', () => {
  let api: ComprasServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(ComprasServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('CP-COM-001: la compra del servidor llega con el costo y el importe al centavo', async () => {
    const r = api.obtenerCompra(COMPRA.id);
    ctl.expectOne(`/api/v1/com/compras/${COMPRA.id}`).flush(COMPRA);
    const v = await r;
    expect(v.ok && v.valor.importeTotal).toBe(473.1);
    expect(v.ok && v.valor.lineas[0].costoUnitario).toBe(47.31);
    expect(v.ok && v.valor.lineas[0].pendiente).toBe(10);
  });

  it('CP-COM-002: la recepción trae el costo promedio resultante con cuatro decimales y lo dañado aparte', async () => {
    const r = api.obtenerRecepcion(RECEPCION.id);
    ctl.expectOne(`/api/v1/com/recepciones/${RECEPCION.id}`).flush(RECEPCION);
    const v = await r;
    const l = v.ok ? v.valor.lineas[0] : null;
    expect(l?.costoPromedioResultante).toBe(40.7832);
    expect(l?.cantidadRecibida).toBe(6);
    expect(l?.cantidadDanada).toBe(1);
    expect(v.ok && v.valor.estadoCompra).toBe('parcial');
  });

  it('CP-COM-003: la devolución trae el importe a favor y el costo al promedio', async () => {
    const r = api.obtenerDevolucion(DEVOLUCION.id);
    ctl.expectOne(`/api/v1/com/devoluciones/${DEVOLUCION.id}`).flush(DEVOLUCION);
    const v = await r;
    expect(v.ok && v.valor.importeAFavor).toBe(94.62);
    expect(v.ok && v.valor.lineas[0].costoUnitario).toBe(40.7832);
  });

  it('CP-COM-004: el historial de costo trae la recepción y si fue corregido', async () => {
    const r = api.listarCostos({ pagina: 1, tamano: 20 });
    ctl
      .expectOne((q) => q.url === '/api/v1/com/costos-historial')
      .flush({ datos: [COSTO], pagina: 1, tamano: 20, total: 1 });
    const v = await r;
    expect(v.ok && v.valor.datos[0].costoUnitario).toBe(47.31);
    expect(v.ok && v.valor.datos[0].corregido).toBe(false);
  });

  it('BR-COM-003: el 422 del servidor conserva `lineas` y dice el tope en palabras de la pantalla', async () => {
    const r = api.registrarDevolucion(
      { devolucionId: 'd', recepcionId: 'r', motivoId: 'm', lineas: [] },
      'k',
    );
    ctl.expectOne('/api/v1/com/devoluciones').flush(TOPE, { status: 422, statusText: 'x' });
    const v = await r;
    expect(!v.ok && v.error.codigo).toBe('BR-COM-003');
    expect(!v.ok && v.error.mensaje).toBe(
      'Lo devuelto no puede exceder lo recibido ni lo que ya se devolvió.',
    );
    expect(!v.ok && (v.error.cuerpo?.['lineas'] as { devolvible: number }[])[0].devolvible).toBe(4);
  });

  it.each([
    'com.compra.ya_registrada',
    'com.compra.transicion_invalida',
    'com.recepcion.no_corregible',
    'com.producto_proveedor.repetido',
    'com.producto_proveedor.codigo_repetido',
    'com.operacion.reintentable',
  ])('CP-COM-005: el código %s del servidor tiene texto propio en la pantalla', async (codigo) => {
    const r = api.cancelarCompra('c', { motivo: 'x', version: 1 }, 'k');
    ctl
      .expectOne('/api/v1/com/compras/c/cancelar')
      .flush(
        { tipo: 'conflicto', codigo, mensaje: 'texto del servidor' },
        { status: 409, statusText: 'x' },
      );
    const v = await r;
    expect(!v.ok && v.error.mensaje).not.toBe('texto del servidor');
    expect(!v.ok && v.error.mensaje.length).toBeGreaterThan(10);
  });
});

describe('Contraste con el servidor real: cotizaciones (IT-052)', () => {
  let api: CotizacionesServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(CotizacionesServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('CP-VEN-001: la cotización trae el total, la vigencia y lo pendiente que calculó el servidor', async () => {
    const r = api.obtener(COTIZACION.id);
    ctl.expectOne(`/api/v1/ven/cotizaciones/${COTIZACION.id}`).flush(COTIZACION);
    const v = await r;
    expect(v.ok && v.valor.total).toBe(464);
    expect(v.ok && v.valor.vigenteHasta).toBe('2026-12-18');
    expect(v.ok && v.valor.lineas[0].pendiente).toBe(4);
  });

  it('CP-VEN-002: convertir devuelve la venta por confirmar con el cálculo firme de la parte', async () => {
    const r = api.convertir(COTIZACION.id, {
      lineas: [{ cotizacionLineaId: COTIZACION.lineas[0].id, cantidad: 1 }],
    });
    ctl.expectOne(`/api/v1/ven/cotizaciones/${COTIZACION.id}/convertir`).flush(PREPARADA);
    const v = await r;
    expect(v.ok && v.valor.calculo.totales.total).toBe(PREPARADA.calculo.totales.total);
    expect(v.ok && v.valor.venta.lineas[0].cantidad).toBe(1);
  });
});
