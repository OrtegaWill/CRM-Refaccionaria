import { Route, Router, Routes } from '@angular/router';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import { DATOS_SECCIONES, DatosSeccion } from '../cascaron/secciones';
import { coincideConBandera, guardiaDeCondicion, guardiaDeSeccion } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { PERMISOS_COM as P, cualquiera, con, todos } from './permisos';

type Condicion = (permisos: readonly PermisoConcedido[]) => boolean;

const seccion = DATOS_SECCIONES.find((s) => s.id === 'compras') as DatosSeccion;
const aSeccion = (router: Router) => router.parseUrl('/compras');
const cargarSeccion = () => import('../ter-cat/seccion').then((m) => m.SeccionConSubsecciones);

interface Pantalla {
  readonly ruta: string;
  readonly titulo: string;
  readonly permiso: string;
  readonly condicion: Condicion;
  readonly cargar: () => Promise<unknown>;
}

/** Las pantallas de COM con el permiso que las habilita (IT-038). El costo pide `cat.costo.consultar`. */
const PANTALLAS_COM: readonly Pantalla[] = [
  {
    ruta: 'directas',
    titulo: 'Compras',
    permiso: P.compra,
    condicion: cualquiera(P.compra, P.recibir),
    cargar: () => import('./compras').then((m) => m.Compras),
  },
  {
    ruta: 'sugerencia',
    titulo: 'Sugerencia de compra',
    permiso: P.compra,
    condicion: con(P.compra),
    cargar: () => import('./sugerencia').then((m) => m.SugerenciaDeCompraPantalla),
  },
  {
    ruta: 'requisiciones',
    titulo: 'Requisiciones',
    permiso: P.requisicion,
    condicion: cualquiera(P.requisicion, P.compra),
    cargar: () => import('./requisiciones').then((m) => m.Requisiciones),
  },
  {
    ruta: 'ordenes',
    titulo: 'Órdenes de compra',
    permiso: P.compra,
    condicion: con(P.compra),
    cargar: () => import('./ordenes').then((m) => m.Ordenes),
  },
  {
    ruta: 'cotizaciones',
    titulo: 'Cotizaciones de proveedor',
    permiso: P.compra,
    condicion: todos(P.compra, P.costo),
    cargar: () => import('./cotizaciones').then((m) => m.Cotizaciones),
  },
  {
    ruta: 'comparacion',
    titulo: 'Comparar cotizaciones',
    permiso: P.compra,
    condicion: todos(P.compra, P.costo),
    cargar: () => import('./cotizacion-comparacion').then((m) => m.CotizacionComparacion),
  },
  {
    ruta: 'documentos-proveedor',
    titulo: 'Documentos del proveedor',
    permiso: P.documentoProveedor,
    condicion: cualquiera(P.documentoProveedor, P.cuentasPorPagar),
    cargar: () => import('./documentos-proveedor').then((m) => m.DocumentosProveedor),
  },
  {
    ruta: 'productos-proveedor',
    titulo: 'Productos por proveedor',
    permiso: P.compra,
    condicion: con(P.compra),
    cargar: () => import('./productos-proveedor').then((m) => m.ProductosProveedor),
  },
  {
    ruta: 'costos',
    titulo: 'Historial de costos',
    permiso: P.costo,
    condicion: con(P.costo),
    cargar: () => import('./costos-historial').then((m) => m.CostosHistorial),
  },
];

const SUBSECCIONES: readonly DatosDeSubseccion[] = PANTALLAS_COM.map((p) => ({
  ruta: p.ruta,
  titulo: p.titulo,
  permiso: p.permiso,
  condicion: p.condicion,
}));

/**
 * Rutas de COM (IT-038), detrás de la bandera `com`: apagada, `canMatch` falla y `/compras` sigue siendo la pantalla pendiente.
 * La sección pide además que el tipo de esta PC admita el módulo (`modulosDeLaPc`): lo decide `guardiaDeSeccion`. Cada
 * subsección lleva su permiso.
 */
export const rutasCom: Routes = [
  {
    path: 'compras',
    title: 'Compras',
    canMatch: [coincideConBandera('com')],
    canActivate: [guardiaDeSeccion(seccion)],
    loadComponent: cargarSeccion,
    data: {
      titulo: 'Compras',
      subsecciones: SUBSECCIONES,
      raiz: '/compras',
      // Diseño 2026-12 (prototipo): estas como pestañas; las demás, en «Más opciones».
      principales: ['directas', 'sugerencia', 'ordenes', 'comparacion'],
    },
    children: PANTALLAS_COM.map((p) => ({
      path: p.ruta,
      title: p.titulo,
      canActivate: [guardiaDeCondicion(p.condicion, 'com', aSeccion)],
      loadComponent: p.cargar as Route['loadComponent'],
    })),
  },
];
