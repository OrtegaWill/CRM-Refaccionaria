import { Router, Routes } from '@angular/router';
import { DATOS_SECCIONES, DatosSeccion } from './cascaron/secciones';
import {
  PERMISO_BITACORA,
  PERMISO_CATALOGOS,
  PERMISO_EXPORTACIONES,
  PERMISO_MODULOS,
  PERMISO_PARAMETROS,
  PERMISO_SERIES,
  puedeAutorizar,
} from './administracion/compartido/permisos';
import {
  coincideConBandera,
  guardiaDeCondicion,
  guardiaDePermiso,
  guardiaDeSeccion,
} from './guardias/guardias';
import { rutasMuestra } from './muestra.rutas';
import { rutasInv } from './inventarios/rutas';
import { rutasCom } from './compras/rutas';
import { rutasReportes } from './reportes/rutas';
import { rutasFin } from './credito/rutas';
import { rutasVenPos } from './ventas/rutas';
import { rutasTerCat } from './ter-cat/rutas';
import { rutasCrm } from './crm/rutas';
import { rutaPendienteDeTaller, rutasTaller } from './taller/rutas';
import { rutaInicioCrm } from './inicio/rutas';
import { rutasFiscalDeAdministracion } from './fiscal/rutas';

const SECCION_ADMINISTRACION = DATOS_SECCIONES.find(
  (s) => s.id === 'administracion',
) as DatosSeccion;
/** Sin permiso para una subsección, `/administracion` elige otra o muestra el estado vacío. */
const aAdministracion = (router: Router) => router.parseUrl('/administracion');

/**
 * Inicio y una ruta por sección del riel, todas con la pantalla «pendiente» hasta que llegue la
 * entrega de cada módulo (POS queda fuera de IT-012). Administración es real desde IT-016.
 */
export const routes: Routes = [
  // IT-061: con la bandera `crm`, el inicio lleva «Mis pendientes»; apagada, no coincide y sigue la pantalla pendiente.
  rutaInicioCrm,
  {
    path: '',
    pathMatch: 'full',
    title: 'Inicio',
    // Diseño 2026-12: el inicio del prototipo (indicadores, lo que pide atención y accesos rápidos).
    loadComponent: () => import('./inicio/tablero-de-inicio').then((m) => m.TableroDeInicio),
    data: { titulo: 'Inicio' },
  },
  {
    path: 'administracion',
    title: 'Administración',
    loadComponent: () => import('./administracion/administracion').then((m) => m.Administracion),
    canActivate: [guardiaDeSeccion(SECCION_ADMINISTRACION)],
    children: [
      {
        path: 'usuarios',
        title: 'Usuarios',
        canActivate: [guardiaDePermiso('core.usuario.administrar', undefined, aAdministracion)],
        loadComponent: () => import('./administracion/usuarios/usuarios').then((m) => m.Usuarios),
      },
      {
        path: 'roles',
        title: 'Roles',
        canActivate: [guardiaDePermiso('core.rol.administrar', undefined, aAdministracion)],
        loadComponent: () => import('./administracion/roles/roles').then((m) => m.Roles),
      },
      {
        path: 'sucursales',
        title: 'Sucursales y empresa',
        canActivate: [guardiaDePermiso('core.sucursal.administrar', undefined, aAdministracion)],
        loadComponent: () =>
          import('./administracion/sucursales/sucursales').then((m) => m.Sucursales),
      },
      {
        path: 'pcs',
        title: 'PCs',
        canActivate: [
          guardiaDePermiso('syn.dispositivo.administrar', 'pcConParDeClaves', aAdministracion),
        ],
        loadComponent: () => import('./administracion/pcs/pcs').then((m) => m.Pcs),
      },
      // SPEC-CORE-002 (IT-020): detrás de la bandera `core002`, apagada hasta que exista su servidor.
      {
        path: 'autorizaciones',
        title: 'Autorizaciones',
        canActivate: [guardiaDeCondicion(puedeAutorizar, 'core002', aAdministracion)],
        loadComponent: () =>
          import('./administracion/autorizaciones/autorizaciones').then((m) => m.Autorizaciones),
      },
      {
        path: 'bitacora',
        title: 'Bitácora',
        canActivate: [guardiaDePermiso(PERMISO_BITACORA, 'core002', aAdministracion)],
        loadComponent: () => import('./administracion/bitacora/bitacora').then((m) => m.Bitacora),
      },
      // IT-892: solo ver las exportaciones de la empresa; con la interfaz de REP (bandera `rep`).
      {
        path: 'exportaciones',
        title: 'Exportaciones',
        canActivate: [guardiaDePermiso(PERMISO_EXPORTACIONES, 'rep', aAdministracion)],
        loadComponent: () =>
          import('./administracion/exportaciones/exportaciones').then(
            (m) => m.ExportacionesDeLaEmpresa,
          ),
      },
      {
        path: 'parametros',
        title: 'Parámetros',
        canActivate: [guardiaDePermiso(PERMISO_PARAMETROS, 'core002', aAdministracion)],
        loadComponent: () =>
          import('./administracion/parametros/parametros').then((m) => m.Parametros),
      },
      {
        path: 'catalogos',
        title: 'Catálogos',
        canActivate: [guardiaDePermiso(PERMISO_CATALOGOS, 'core002', aAdministracion)],
        loadComponent: () =>
          import('./administracion/catalogos/catalogos').then((m) => m.Catalogos),
      },
      {
        path: 'series',
        title: 'Series de folios',
        canActivate: [guardiaDePermiso(PERMISO_SERIES, 'core002', aAdministracion)],
        loadComponent: () => import('./administracion/series/series').then((m) => m.Series),
      },
      {
        path: 'modulos',
        title: 'Módulos',
        canActivate: [guardiaDePermiso(PERMISO_MODULOS, 'core002', aAdministracion)],
        loadComponent: () => import('./administracion/modulos/modulos').then((m) => m.Modulos),
      },
      // IT-630 (SPEC-SYN-004 §8).
      {
        path: 'licencia',
        title: 'Licencia',
        canActivate: [guardiaDePermiso(PERMISO_PARAMETROS, 'core002', aAdministracion)],
        loadComponent: () => import('./administracion/licencia/licencia').then((m) => m.Licencia),
      },
      // IT-709 (SPEC-SYN-002 §8.5): versiones de precios en espera; el permiso lo siembra IT-704.
      {
        path: 'versiones-en-espera',
        title: 'Versiones en espera',
        canActivate: [guardiaDePermiso('syn.version.confirmar', undefined, aAdministracion)],
        loadComponent: () =>
          import('./administracion/versiones-en-espera/versiones-en-espera').then(
            (m) => m.VersionesEnEsperaPantalla,
          ),
      },
      // IT-1324 (SPEC-SYN-002 §8.9): saltos de folios de una restauración; solo en el servidor de la sucursal.
      {
        path: 'saltos-de-folios',
        title: 'Saltos de folios',
        canActivate: [guardiaDePermiso('syn.salto_folios.solicitar', undefined, aAdministracion)],
        loadComponent: () =>
          import('./administracion/saltos-de-folios/saltos-de-folios').then(
            (m) => m.SaltosDeFoliosPantalla,
          ),
      },
      // IT-073: configuración fiscal, detrás de la bandera `fis` (apagada: no coincide).
      ...rutasFiscalDeAdministracion,
    ],
  },
  // IT-855: teléfonos y tabletas. Sin permiso: quien la abre todavía no tiene sesión; la protege el código de un uso.
  {
    path: 'autorizar-equipo',
    title: 'Autorizar equipo',
    canMatch: [coincideConBandera('pcConParDeClaves')],
    loadComponent: () =>
      import('./autorizar-equipo/autorizar-equipo').then((m) => m.AutorizarEquipo),
  },
  // IT-029 (C4): a donde lleva la guardia de sección cuando el tipo de esta PC no admite el módulo.
  {
    path: 'modulo-no-admitido',
    title: 'Módulo no disponible en esta PC',
    loadComponent: () =>
      import('./modulo-no-admitido/modulo-no-admitido').then((m) => m.ModuloNoAdmitido),
  },
  // IT-024: antes de las pantallas pendientes, detrás de la bandera `terCat` (apagada: no coinciden).
  ...rutasTerCat,
  // IT-030: detrás de la bandera `inv` (apagada: no coinciden y `/existencias` sigue pendiente).
  ...rutasInv,
  // IT-033: detrás de la bandera `venPos` (apagada: no coinciden y `/venta`, `/ventas` y `/caja` siguen pendientes).
  ...rutasVenPos,
  // IT-038: detrás de las banderas `com` y `fin` (apagadas: no coinciden y `/compras` y `/credito` siguen pendientes).
  ...rutasCom,
  // IT-057: detrás de la bandera `rep` (apagada: sin ruta, sin menú y sin peticiones a `/rep`).
  ...rutasReportes,
  ...rutasFin,
  // IT-061: detrás de la bandera `crm` (apagada: no coincide y no hay menú ni ruta de seguimiento).
  ...rutasCrm,
  // IT-389: detrás de la bandera `taller` (encendida, DEC-336; apagada con `banderas.json`, `/taller` sigue pendiente y sin `/tal`).
  ...rutasTaller,
  ...rutaPendienteDeTaller,
  ...DATOS_SECCIONES.filter((s) => s.id !== 'administracion' && s.id !== 'seguimiento').map(
    (s) => ({
      path: s.ruta.slice(1),
      title: s.titulo,
      loadComponent: () =>
        import('./pantalla-pendiente/pantalla-pendiente').then((m) => m.PantallaPendiente),
      data: { titulo: s.titulo },
      // Cada sección nueva se cierra con los permisos de su módulo (IT-017).
      canActivate: [guardiaDeSeccion(s)],
    }),
  ),
  ...rutasMuestra,
];
