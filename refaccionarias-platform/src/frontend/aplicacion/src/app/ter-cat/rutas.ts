import { Router, Routes } from '@angular/router';
import type { Banderas } from '@nucleo/configuracion/entorno';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import { DATOS_SECCIONES, DatosSeccion } from '../cascaron/secciones';
import { coincideConBandera, guardiaDePermiso, guardiaDeSeccion } from '../guardias/guardias';
import { HIJAS_AUT, SUBSECCIONES_AUT } from '../automotriz/rutas';
import { PERMISO_CONSUMOS, PERMISOS_CAT, PERMISOS_TER } from './permisos';

/** Una subsección de `/clientes` o `/catalogo`: su ruta, su título y el permiso que la habilita. */
export interface DatosDeSubseccion {
  readonly ruta: string;
  readonly titulo: string;
  readonly permiso: string;
  /** IT-030: si viene, decide en lugar del permiso simple (por ejemplo, cualquiera de varios). */
  readonly condicion?: (permisos: readonly PermisoConcedido[]) => boolean;
  /** IT-032: si viene, la subsección solo existe con esa bandera encendida. */
  readonly bandera?: keyof Banderas;
}

const seccion = (id: string) => DATOS_SECCIONES.find((s) => s.id === id) as DatosSeccion;
const cargar = () => import('./seccion').then((m) => m.SeccionConSubsecciones);

const SUBSECCIONES_TER: readonly DatosDeSubseccion[] = [
  { ruta: 'terceros', titulo: 'Terceros', permiso: PERMISOS_TER.consultar },
  { ruta: 'unidades', titulo: 'Unidades', permiso: PERMISOS_TER.unidades },
  { ruta: 'clasificaciones', titulo: 'Clasificaciones', permiso: PERMISOS_TER.consultar },
  { ruta: 'importacion', titulo: 'Importación', permiso: PERMISOS_TER.importar },
  // IT-620 (SPEC-VEN-004): documentos de VEN, solo con la bandera `venPos`.
  {
    ruta: 'consumos',
    titulo: 'Consumos por unidad',
    permiso: PERMISO_CONSUMOS,
    bandera: 'venPos',
  },
];

const SUBSECCIONES_CAT: readonly DatosDeSubseccion[] = [
  { ruta: 'conceptos', titulo: 'Conceptos', permiso: PERMISOS_CAT.consultarConceptos },
  { ruta: 'clasificaciones', titulo: 'Clasificaciones', permiso: PERMISOS_CAT.consultarConceptos },
  { ruta: 'impuestos', titulo: 'Impuestos', permiso: PERMISOS_CAT.consultarConceptos },
  { ruta: 'margenes', titulo: 'Margen mínimo', permiso: PERMISOS_CAT.consultarCosto },
  { ruta: 'listas', titulo: 'Listas de precios', permiso: PERMISOS_CAT.consultarPrecios },
  { ruta: 'precios', titulo: 'Precios', permiso: PERMISOS_CAT.consultarPrecios },
  // IT-600 (SPEC-CAT-002): la política es de la empresa; el precio, de la sucursal de la sesión.
  {
    ruta: 'politicas-sucursal',
    titulo: 'Política por sucursal',
    permiso: PERMISOS_CAT.administrarPrecios,
  },
  {
    ruta: 'precios-sucursal',
    titulo: 'Precios de sucursal',
    permiso: PERMISOS_CAT.consultarPrecios,
  },
  { ruta: 'importacion', titulo: 'Importación', permiso: PERMISOS_CAT.administrarConceptos },
  // IT-032: las de AUT, solo con la bandera `aut`.
  ...SUBSECCIONES_AUT,
];

const aSeccion = (ruta: string) => (router: Router) => router.parseUrl(ruta);

/**
 * Rutas de TER y CAT (IT-024), detrás de la bandera `terCat`: apagada, `canMatch` falla y `/clientes` y
 * `/catalogo` siguen siendo la pantalla pendiente de siempre. Cada subsección lleva su permiso.
 */
export const rutasTerCat: Routes = [
  {
    path: 'clientes',
    title: 'Clientes',
    canMatch: [coincideConBandera('terCat')],
    canActivate: [guardiaDeSeccion(seccion('clientes'))],
    loadComponent: cargar,
    data: { titulo: 'Clientes', subsecciones: SUBSECCIONES_TER },
    children: [
      {
        path: 'terceros',
        title: 'Terceros',
        canActivate: [guardiaDePermiso(PERMISOS_TER.consultar, 'terCat', aSeccion('/clientes'))],
        loadComponent: () => import('../terceros/terceros').then((m) => m.Terceros),
      },
      {
        path: 'terceros/:id',
        title: 'Ficha del tercero',
        canActivate: [guardiaDePermiso(PERMISOS_TER.consultar, 'terCat', aSeccion('/clientes'))],
        loadComponent: () => import('../terceros/tercero-ficha').then((m) => m.TerceroFicha),
      },
      {
        path: 'unidades',
        title: 'Unidades',
        canActivate: [guardiaDePermiso(PERMISOS_TER.unidades, 'terCat', aSeccion('/clientes'))],
        loadComponent: () => import('../terceros/unidades').then((m) => m.Unidades),
      },
      {
        path: 'clasificaciones',
        title: 'Clasificaciones y tipos de unidad',
        canActivate: [guardiaDePermiso(PERMISOS_TER.consultar, 'terCat', aSeccion('/clientes'))],
        loadComponent: () =>
          import('../terceros/clasificaciones-ter').then((m) => m.ClasificacionesTer),
      },
      {
        path: 'importacion',
        title: 'Importar clientes y proveedores',
        canActivate: [guardiaDePermiso(PERMISOS_TER.importar, 'terCat', aSeccion('/clientes'))],
        loadComponent: () =>
          import('../terceros/importacion-terceros').then((m) => m.ImportacionDeTercerosPantalla),
      },
      {
        path: 'consumos',
        title: 'Consumos por unidad',
        canActivate: [guardiaDePermiso(PERMISO_CONSUMOS, 'venPos', aSeccion('/clientes'))],
        loadComponent: () =>
          import('../terceros/consumos-por-unidad').then((m) => m.ConsumosPorUnidad),
      },
    ],
  },
  {
    path: 'catalogo',
    title: 'Catálogo',
    canMatch: [coincideConBandera('terCat')],
    canActivate: [guardiaDeSeccion(seccion('catalogo'))],
    loadComponent: cargar,
    data: { titulo: 'Catálogo', subsecciones: SUBSECCIONES_CAT },
    children: [
      {
        path: 'conceptos',
        title: 'Conceptos',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.consultarConceptos, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () => import('../catalogo/conceptos').then((m) => m.Conceptos),
      },
      {
        path: 'clasificaciones',
        title: 'Clasificaciones',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.consultarConceptos, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () => import('../catalogo/clasificaciones').then((m) => m.Clasificaciones),
      },
      {
        path: 'impuestos',
        title: 'Impuestos',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.consultarConceptos, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () => import('../catalogo/impuestos').then((m) => m.Impuestos),
      },
      {
        path: 'margenes',
        title: 'Margen mínimo',
        // Revela el costo: sin `cat.costo.consultar` no se ofrece ni se abre.
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.consultarCosto, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () => import('../catalogo/margenes').then((m) => m.Margenes),
      },
      {
        path: 'listas',
        title: 'Listas de precios',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.consultarPrecios, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () => import('../catalogo/listas').then((m) => m.Listas),
      },
      {
        path: 'precios',
        title: 'Precios',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.consultarPrecios, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () => import('../catalogo/precios').then((m) => m.Precios),
      },
      {
        path: 'politicas-sucursal',
        title: 'Política por sucursal',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.administrarPrecios, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () =>
          import('../catalogo/politicas-sucursal').then((m) => m.PoliticasDeSucursal),
      },
      {
        path: 'precios-sucursal',
        title: 'Precios de sucursal',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.consultarPrecios, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () =>
          import('../catalogo/precios-sucursal').then((m) => m.PreciosDeSucursal),
      },
      {
        path: 'importacion',
        title: 'Importación',
        canActivate: [
          guardiaDePermiso(PERMISOS_CAT.administrarConceptos, 'terCat', aSeccion('/catalogo')),
        ],
        loadComponent: () => import('../catalogo/importacion').then((m) => m.Importacion),
      },
      ...HIJAS_AUT,
    ],
  },
];
