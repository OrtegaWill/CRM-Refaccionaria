import { Route, Router } from '@angular/router';
import { guardiaDeCondicion } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { PERMISOS_AUT, con } from './permisos';

const aCatalogo = (router: Router) => router.parseUrl('/catalogo');

interface Pantalla {
  readonly ruta: string;
  readonly titulo: string;
  readonly permiso: string;
  readonly cargar: () => Promise<unknown>;
}

/** Las pantallas de AUT (IT-032) y el permiso que habilita cada una. Detrás de la bandera `aut`. */
const PANTALLAS: readonly Pantalla[] = [
  {
    ruta: 'buscar',
    titulo: 'Buscar partes',
    permiso: PERMISOS_AUT.consultar,
    cargar: () => import('./busqueda-mostrador').then((m) => m.BusquedaMostrador),
  },
  {
    ruta: 'vehiculos',
    titulo: 'Partes por vehículo',
    permiso: PERMISOS_AUT.consultar,
    cargar: () => import('./navegacion-por-vehiculo').then((m) => m.NavegacionPorVehiculo),
  },
  {
    ruta: 'aplicaciones',
    titulo: 'Aplicaciones',
    permiso: PERMISOS_AUT.revisar,
    cargar: () => import('./aplicaciones').then((m) => m.Aplicaciones),
  },
  {
    ruta: 'referencias-cruzadas',
    titulo: 'Referencias cruzadas',
    permiso: PERMISOS_AUT.revisar,
    cargar: () => import('./referencias-cruzadas').then((m) => m.ReferenciasCruzadas),
  },
  {
    ruta: 'vinculos',
    titulo: 'Vínculos y números alternos',
    permiso: PERMISOS_AUT.revisar,
    cargar: () => import('./vinculos-y-numeros').then((m) => m.VinculosYNumeros),
  },
  {
    ruta: 'versiones',
    titulo: 'Versiones del catálogo',
    permiso: PERMISOS_AUT.importar,
    cargar: () => import('./versiones').then((m) => m.Versiones),
  },
];

/**
 * Subsecciones de `/catalogo` que agrega AUT (IT-032). Con la bandera `aut` apagada no aparecen en el menú ni se
 * abren: `/catalogo` no cambia en nada.
 */
export const SUBSECCIONES_AUT: readonly DatosDeSubseccion[] = PANTALLAS.map((p) => ({
  ruta: p.ruta,
  titulo: p.titulo,
  permiso: p.permiso,
  bandera: 'aut',
}));

/** Las rutas hijas de `/catalogo`, cada una con su permiso y la bandera `aut`. */
export const HIJAS_AUT: readonly Route[] = PANTALLAS.map((p) => ({
  path: p.ruta,
  title: p.titulo,
  canActivate: [guardiaDeCondicion(con(p.permiso), 'aut', aCatalogo)],
  loadComponent: p.cargar as Route['loadComponent'],
}));
