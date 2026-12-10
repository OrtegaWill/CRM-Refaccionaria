/**
 * Componentes pesados del Design System (tabla, selector, búsqueda, segmentado, pestañas y contador).
 * Se importan de `@ui/pesados` y solo desde código de carga diferida: si el código inicial los
 * importara, arrastraría al paquete inicial el CDK de listas virtuales y de overlays (IT-016, bundle).
 */
export { Busqueda } from './busqueda/busqueda';
export type { TamanoBusqueda } from './busqueda/busqueda';
export { Tabla } from './tabla/tabla';
export { ALTO_FILA_BASE, filasQueCaben } from './tabla/alto-fila';
export {
  AjusteFilas,
  FILAS_EN_PAGINA,
  FilasServicio,
  InterruptorFilas,
  recargarAlCambiarTamano,
} from './tabla/ajuste-filas';
export type {
  ClaveFila,
  ColumnaTabla,
  DireccionOrden,
  ModoSeleccion,
  OrdenTabla,
  VarianteVacioTabla,
  TipoColumna,
} from './tabla/tabla';
export { Selector } from './selector/selector';
export type { OpcionSelector } from './selector/selector';
export { Segmentado } from './segmentado/segmentado';
export type { OpcionSegmentada } from './segmentado/segmentado';
export { Pestanas } from './pestanas/pestanas';
export type { ActivacionPestanas, Pestana } from './pestanas/pestanas';
export { Contador } from './contador/contador';
export type { TamanoContador } from './contador/contador';
