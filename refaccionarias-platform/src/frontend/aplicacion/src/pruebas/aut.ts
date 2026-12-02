import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture } from '@angular/core/testing';
import { API, asentar, boton, capa, configurar } from './aplicacion';
import { elegirOpcion } from './inv';
import { pagina } from './ter-cat';

/** Datos de prueba compartidos por las pantallas de AUT (IT-032). Son inventados: ningún dato del negocio. */
export const AUT = `${API}/aut`;

export const MARCA_A = { id: 'm-1', clave: 'MA', nombre: 'Marca de prueba', origen: 'empresa' };
export const MODELO_A = {
  id: 'mo-1',
  marcaId: 'm-1',
  nombre: 'Modelo de prueba',
  origen: 'empresa',
};
export const CONFIG_A = {
  id: 'cf-1',
  modeloId: 'mo-1',
  anio: 2020,
  motor: 'Motor de prueba 1.0',
  region: 'MX',
  origen: 'empresa',
};
export const CONFIG_B = { ...CONFIG_A, id: 'cf-2', motor: 'Motor de prueba 2.0' };
export const CONFIG_SIN_MOTOR = { ...CONFIG_A, id: 'cf-3', motor: null };

const APL = { id: 'a-1', posicion: 'delantera', lado: 'ambos', revisada: true };
const BASE = {
  marca: 'Marca de la pieza',
  estado: 'activo',
  tipoOpcion: 'original',
  coincidencia: 'codigoInterno',
};
export const RES_APLICA = {
  ...BASE,
  conceptoId: 'k-1',
  codigo: 'COD-A1',
  nombre: 'Pieza de prueba aplica',
  compatibilidad: 'aplica',
  aplicacion: APL,
  existencia: 5,
  precio: 123.45,
};
export const RES_VERIFICAR = {
  ...BASE,
  conceptoId: 'k-2',
  codigo: 'COD-V2',
  nombre: 'Pieza de prueba verificar',
  tipoOpcion: 'equivalente',
  compatibilidad: 'verificar',
  aplicacion: { ...APL, id: 'a-2', revisada: false },
  existencia: 3,
  precio: 80,
};
/** El servidor manda precio por error aunque no hay existencia: la pantalla no debe mostrarlo. */
export const RES_SIN_APLICACION = {
  ...BASE,
  conceptoId: 'k-3',
  codigo: 'COD-S3',
  nombre: 'Pieza de prueba sin aplicación',
  tipoOpcion: 'generica',
  compatibilidad: 'sinAplicacion',
  existencia: 0,
  precio: 777.77,
};
export const RES_REEMPLAZADA = {
  ...BASE,
  conceptoId: 'k-4',
  codigo: 'COD-R4',
  nombre: 'Pieza de prueba reemplazada',
  estado: 'sustituido',
  compatibilidad: 'aplica',
  aplicacion: APL,
  existencia: 2,
  precio: 55,
  sustituto: {
    conceptoId: 'k-5',
    codigo: 'COD-N5',
    nombre: 'Pieza de prueba nueva',
    relacion: 'sustituidoPor',
  },
};
export const RES_NUEVA = {
  ...BASE,
  conceptoId: 'k-5',
  codigo: 'COD-N5',
  nombre: 'Pieza de prueba nueva',
  compatibilidad: 'aplica',
  aplicacion: APL,
  existencia: 9,
  precio: 66,
};
export const RES_SIN_VEHICULO = {
  ...BASE,
  conceptoId: 'k-6',
  codigo: 'COD-X6',
  nombre: 'Pieza de prueba sin vehículo',
  compatibilidad: 'sinVehiculo',
  existencia: 1,
  precio: 10,
};

export const respuestaDeBusqueda = (datos: object[], extra: object = {}) => ({
  ...pagina(datos),
  avisos: [],
  sugerencias: [],
  ...extra,
});

export const FICHA_A = {
  concepto: {
    id: 'k-1',
    codigo: 'COD-A1',
    nombre: 'Pieza de prueba aplica',
    estado: 'activo',
    marca: 'Marca de la pieza',
  },
  partes: [
    {
      parteReferenciaId: 'p-1',
      numero: 'PRUEBA-0001',
      descripcion: 'Parte de referencia de prueba',
      tipoParte: 'Tipo de prueba',
      tipoOpcion: 'original',
    },
  ],
  numerosAlternos: [{ numero: 'ALT-0001' }],
  aplicaciones: {
    datos: [
      {
        id: 'a-1',
        configuracion: {
          marca: 'Marca de prueba',
          modelo: 'Modelo de prueba',
          anio: 2020,
          motor: 'Motor de prueba 1.0',
          region: 'MX',
        },
        posicion: 'delantera',
        lado: 'ambos',
        nota: null,
        fuente: 'Fuente de prueba',
        revisada: true,
      },
    ],
    pagina: 1,
    tamano: 20,
    total: 1,
  },
  alternativas: [
    {
      conceptoId: 'k-2',
      codigo: 'COD-V2',
      nombre: 'Pieza de prueba verificar',
      relacion: 'equivalente',
      tipoOpcion: 'equivalente',
      existencia: 3,
      precio: 80,
    },
  ],
  disponibilidad: { estado: 'disponible', existencia: 5 },
  precio: 123.45,
  accion: 'vender',
};

export const PERMISOS_BUSQUEDA = [
  'cat.producto.consultar',
  'cat.precio.consultar',
  'inv.existencia.consultar',
];

/** La petición GET a `/aut/<ruta>` que cumple los parámetros dados (el orden de los parámetros no importa). */
export function peticion(
  ctl: HttpTestingController,
  ruta: string,
  params: Record<string, string> = {},
) {
  return ctl.expectOne(
    (r) =>
      r.url === `${AUT}/${ruta}` && Object.entries(params).every(([k, v]) => r.params.get(k) === v),
    `${ruta} ${JSON.stringify(params)}`,
  );
}

/** Las peticiones pendientes a `/aut/<ruta>`. */
export const pendientes = (ctl: HttpTestingController, ruta: string) =>
  ctl.match((r) => r.url === `${AUT}/${ruta}`);

export const configurarAut = () => configurar();

/**
 * Elige el vehículo con el diálogo de la pantalla, como lo haría una persona: marca, modelo, año y motor. Deja
 * respondidas las listas y devuelve cuando el diálogo ya se cerró.
 */
export async function elegirVehiculoPorDialogo(
  f: ComponentFixture<unknown>,
  ctl: HttpTestingController,
  el: HTMLElement,
  motor = 'Motor de prueba 1.0',
  configs: object[] = [CONFIG_A, CONFIG_B],
): Promise<void> {
  const abre = boton(el, 'Elegir vehículo') ?? boton(el, 'Cambiar vehículo');
  abre?.click();
  await asentar(f);
  peticion(ctl, 'vehiculos/marcas').flush(pagina([MARCA_A], 200));
  await asentar(f);
  await elegirOpcion(() => asentar(f), capa(), 'Marca', 'Marca de prueba');
  peticion(ctl, 'vehiculos/modelos', { marcaId: 'm-1' }).flush(pagina([MODELO_A], 200));
  await asentar(f);
  await elegirOpcion(() => asentar(f), capa(), 'Modelo', 'Modelo de prueba');
  peticion(ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1' }).flush(pagina(configs, 200));
  await asentar(f);
  await elegirOpcion(() => asentar(f), capa(), 'Año', '2020');
  peticion(ctl, 'vehiculos/configuraciones', { modeloId: 'mo-1', anio: '2020' }).flush(
    pagina(configs, 200),
  );
  await asentar(f);
  await elegirOpcion(() => asentar(f), capa(), 'Motor', motor);
}

export const APLICACION_A = {
  id: 'ap-1',
  parteReferenciaId: 'p-1',
  parte: { numero: 'PRUEBA-0001', descripcion: 'Parte de referencia de prueba' },
  configuracionId: 'cf-1',
  configuracion: {
    marca: 'Marca de prueba',
    modelo: 'Modelo de prueba',
    anio: 2020,
    motor: 'Motor de prueba 1.0',
    region: 'MX',
  },
  posicion: 'delantera',
  lado: 'ambos',
  nota: null,
  fuente: 'Fuente de prueba',
  estado: 'vigente',
  revisada: false,
  revisadaPor: null,
  revisadaEn: null,
  versionCatalogoId: null,
  origen: 'empresa',
  version: 3,
  creadoEn: '2026-12-01T10:00:00-06:00',
};

export const CRUCE_A = {
  id: 'rc-1',
  numeroOrigen: 'ORIG-001',
  numeroOrigenNormalizado: 'ORIG001',
  numeroDestino: 'DEST-002',
  numeroDestinoNormalizado: 'DEST002',
  tipo: 'sustitucion',
  direccion: 'origenADestino',
  nota: null,
  fuente: 'Fuente de prueba',
  estado: 'vigente',
  versionCatalogoId: null,
  origen: 'empresa',
  version: 2,
};

export const VERSION_A = {
  id: 'v-1',
  numero: 3,
  estado: 'validada',
  nombreArchivo: 'paquete-prueba.csv',
  hash: 'h1',
  totalFilas: 10,
  filasProcesadas: 10,
  filasConError: 0,
  resumen: { aplicaciones: { creados: 8, actualizados: 1, sinCambio: 1, retirados: 0 } },
  errores: [],
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  validadaEn: '2026-12-01T10:05:00-06:00',
  activadaEn: null,
  origen: 'empresa',
  version: 4,
};
