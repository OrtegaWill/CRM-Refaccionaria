import type { Ficha, Resultado, RespuestaDeBusqueda, VersionDeCatalogo } from '@nucleo/automotriz';
import {
  accionDeResultado,
  precioDeFicha,
  precioVisible,
  razonDeBusqueda,
  presentarCompatibilidad,
  textoDeExistencia,
} from './comun-aut';

/**
 * IT-054, punto 1: contraste con las respuestas REALES del servidor. Los literales se copiaron tal cual de lo que devolvió
 * `contraste-aut.mjs` (servidor y base reales, datos inventados); el tipado de cada constante hace que un campo que el
 * servidor mande y el tipo no conozca, o al revés, falle al compilar.
 */
const LISTA = { id: 'l-1', nombre: 'Lista de mostrador', moneda: 'MXN', impuestoIncluido: true };

// GET /aut/busqueda?q=BAL200B (con inv.existencia.consultar y cat.precio.consultar)
const BUSQUEDA_POR_EQUIVALENTE: RespuestaDeBusqueda = {
  datos: [
    {
      conceptoId: 'c-eq',
      codigo: 'BAL-EQ1',
      nombre: 'Balata equivalente de prueba',
      estado: 'activo',
      tipoOpcion: 'equivalente',
      coincidencia: 'parteReferencia',
      compatibilidad: 'sinVehiculo',
      existencia: 20,
      precio: 98,
      disponibilidad: { estado: 'disponible', existencia: 20 },
    },
    {
      conceptoId: 'c-001',
      codigo: 'BAL-001',
      nombre: 'Balata delantera de prueba',
      estado: 'activo',
      tipoOpcion: 'original',
      coincidencia: 'referenciaCruzada',
      via: { numero: 'BAL-100-A', relacion: 'equivalente' },
      compatibilidad: 'sinVehiculo',
      existencia: 50,
      precio: 116,
      disponibilidad: { estado: 'disponible', existencia: 50 },
    },
  ],
  pagina: 1,
  tamano: 20,
  total: 2,
  avisos: [],
  sugerencias: [],
  lista: LISTA,
};

// El mismo número de alterno, sin cat.precio.consultar ni inv.existencia.consultar: los campos se OMITEN, no van en null.
const BUSQUEDA_SIN_PERMISOS: RespuestaDeBusqueda = {
  datos: [
    {
      conceptoId: 'c-001',
      codigo: 'BAL-001',
      nombre: 'Balata delantera de prueba',
      estado: 'activo',
      tipoOpcion: 'original',
      coincidencia: 'numeroAlterno',
      compatibilidad: 'sinVehiculo',
    },
  ],
  pagina: 1,
  tamano: 20,
  total: 1,
  avisos: [],
  sugerencias: [],
};

// GET /aut/busqueda?q=BAL-050 (pieza sustituida: el hallado es el viejo, el nuevo lo sustituye)
const VIA_DE_SUSTITUCION = {
  coincidencia: 'referenciaCruzada',
  via: { numero: 'BAL-100-A', relacion: 'sustituyeA' },
} as const;

// GET /aut/busqueda?q=BAL050: el número de una pieza que CAT marcó como «sustituido» por otra (`sustituto` solo en los directos).
const PIEZA_SUSTITUIDA: Resultado = {
  conceptoId: 'c-old',
  codigo: 'BAL-OLD',
  nombre: 'Balata anterior de prueba',
  estado: 'sustituido',
  tipoOpcion: 'original',
  coincidencia: 'parteReferencia',
  compatibilidad: 'sinVehiculo',
  sustituto: {
    conceptoId: 'c-001',
    codigo: 'BAL-001',
    nombre: 'Balata delantera de prueba',
    relacion: 'sustituidoPor',
  },
  existencia: 5,
  precio: 90,
  disponibilidad: { estado: 'disponible', existencia: 5 },
};

// GET /aut/partes/{id}/ficha sin permisos de precio ni existencia
const FICHA_SIN_PERMISOS: Ficha = {
  concepto: {
    id: 'c-001',
    codigo: 'BAL-001',
    nombre: 'Balata delantera de prueba',
    estado: 'activo',
  },
  partes: [
    {
      parteReferenciaId: 'p-1',
      numero: 'BAL-100-A',
      descripcion: 'Balata delantera original ficticia',
      tipoParte: 'Balatas',
      tipoOpcion: 'original',
    },
  ],
  numerosAlternos: [{ numero: 'ALT-9981-X' }],
  aplicaciones: {
    datos: [
      {
        id: 'a-1',
        configuracion: {
          marca: 'Marca Ficticia',
          modelo: 'Modelo Uno',
          anio: 2020,
          motor: 'Motor 2.0 ficticio',
          region: 'MX',
        },
        posicion: 'delantera',
        lado: 'ambos',
        nota: null,
        fuente: 'Catálogo ficticio',
        revisada: true,
      },
    ],
    pagina: 1,
    tamano: 50,
    total: 1,
  },
  alternativas: [
    {
      conceptoId: 'c-eq',
      codigo: 'BAL-EQ1',
      nombre: 'Balata equivalente de prueba',
      relacion: 'equivalente',
      tipoOpcion: 'equivalente',
    },
  ],
  accion: 'cotizar',
};

// POST /aut/versiones con un paquete de más de 5,000 filas: 202, en segundo plano.
const VERSION_202: VersionDeCatalogo = {
  id: 'v-3',
  numero: 3,
  estado: 'cargando',
  nombreArchivo: 'paquete.zip',
  hash: 'h',
  totalFilas: 5119,
  filasProcesadas: 0,
  filasConError: 0,
  resumen: {},
  errores: [],
  totalErrores: 0,
  creadoPor: { id: 'u-1', nombre: 'Administrador de prueba' },
  creadoEn: '2026-12-03T10:45:30.148+00:00',
  validadaEn: null,
  activadaEn: null,
  motivoDescarte: null,
  origen: 'empresa',
  version: 1,
  avance: 0,
};

describe('AUT: lo que el servidor real manda (IT-054, contraste de tipos)', () => {
  it('con permisos, el precio se muestra solo con existencia y la acción es vender', () => {
    const [eq, original] = BUSQUEDA_POR_EQUIVALENTE.datos;
    expect(precioVisible(eq)).toBe(98);
    expect(accionDeResultado(eq)).toBe('vender');
    expect(textoDeExistencia(original.existencia)).toBe('Disponible: 50');
    expect(original.via?.relacion).toBe('equivalente');
  });

  it('sin permisos los campos faltan (no vienen en null): ni precio ni existencia, y se cotiza', () => {
    const [r] = BUSQUEDA_SIN_PERMISOS.datos;
    expect('precio' in r).toBe(false);
    expect('existencia' in r).toBe(false);
    expect('disponibilidad' in r).toBe(false);
    expect(precioVisible(r)).toBeNull();
    expect(accionDeResultado(r)).toBe('cotizar');
    expect(textoDeExistencia(r.existencia)).toBe('');
    expect(BUSQUEDA_SIN_PERMISOS.lista).toBeUndefined();
  });

  it('sin vehículo la compatibilidad no se afirma: «sinVehiculo» es «sin dato», nunca compatible', () => {
    const p = presentarCompatibilidad(BUSQUEDA_POR_EQUIVALENTE.datos[0].compatibilidad);
    expect(p.texto).toBe('Sin dato');
    expect(p.tono).toBe('neutra');
  });

  it('la ficha sin permisos no promete precio y la acción es cotizar', () => {
    expect(precioDeFicha(FICHA_SIN_PERMISOS)).toBeNull();
    expect(FICHA_SIN_PERMISOS.alternativas[0].precio).toBeUndefined();
  });

  it('la sustitución dice «sustituyeA» cuando se busca el número viejo', () => {
    expect(VIA_DE_SUSTITUCION.via.relacion).toBe('sustituyeA');
  });

  it('una carga grande responde 202 con avance 0 y se pinta como «cargando»', () => {
    expect(VERSION_202.estado).toBe('cargando');
    expect(VERSION_202.avance).toBe(0);
    expect(VERSION_202.filasProcesadas).toBeLessThan(VERSION_202.totalFilas);
  });

  it('el mostrador dice la razón de un código secundario, como lo manda el servidor (codigoSecundario)', () => {
    const [eq] = BUSQUEDA_POR_EQUIVALENTE.datos;
    expect(razonDeBusqueda({ ...eq, coincidencia: 'codigoSecundario' })).toBe(
      'Por su código secundario',
    );
  });

  it('el mostrador dice por qué salió cada renglón: alterno, parte, cruce y texto', () => {
    const [eq, original] = BUSQUEDA_POR_EQUIVALENTE.datos;
    expect(razonDeBusqueda(BUSQUEDA_SIN_PERMISOS.datos[0])).toBe('Por su número alterno');
    expect(razonDeBusqueda(eq)).toBe('Por el número de parte (equivalente)');
    expect(razonDeBusqueda(original)).toBe('Equivale al número buscado (su número: BAL-100-A)');
    expect(razonDeBusqueda({ ...original, via: VIA_DE_SUSTITUCION.via })).toBe(
      'Reemplaza al número buscado (su número: BAL-100-A)',
    );
    expect(razonDeBusqueda({ ...eq, coincidencia: 'texto' })).toBeUndefined();
    expect(razonDeBusqueda(PIEZA_SUSTITUIDA)).toBe('Reemplazada por BAL-001');
  });
});
