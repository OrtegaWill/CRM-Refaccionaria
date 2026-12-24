import { Route, Router, Routes } from '@angular/router';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import { DATOS_SECCIONES, DatosSeccion } from '../cascaron/secciones';
import { coincideConBandera, guardiaDeCondicion, guardiaDeSeccion } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { PERMISOS_FIN as P, cualquiera, con } from './permisos';

type Condicion = (permisos: readonly PermisoConcedido[]) => boolean;

const seccion = DATOS_SECCIONES.find((s) => s.id === 'credito') as DatosSeccion;
const aSeccion = (router: Router) => router.parseUrl('/credito');
const cargarSeccion = () => import('../ter-cat/seccion').then((m) => m.SeccionConSubsecciones);

interface Pantalla {
  readonly ruta: string;
  readonly titulo: string;
  readonly permiso: string;
  readonly condicion: Condicion;
  readonly cargar: () => Promise<unknown>;
}

/** Las pantallas de FIN con el permiso que las habilita (IT-038). Abonar y devolver dinero piden además cobrar en caja. */
const PANTALLAS_FIN: readonly Pantalla[] = [
  // D7: «Por cobrar» va primero: es la pestaña inicial del menú y a la que abre «Crédito» (antes abría «Crédito de clientes»).
  {
    ruta: 'por-cobrar',
    titulo: 'Por cobrar',
    permiso: P.abono,
    condicion: cualquiera(P.credito, P.abono),
    cargar: () => import('./por-cobrar').then((m) => m.PorCobrar),
  },
  {
    ruta: 'clientes',
    titulo: 'Crédito de clientes',
    permiso: P.credito,
    condicion: con(P.credito),
    cargar: () => import('./linea-credito').then((m) => m.LineaCredito),
  },
  {
    ruta: 'por-pagar',
    titulo: 'Por pagar',
    permiso: P.cxpAdministrar,
    condicion: cualquiera(P.cxpAdministrar, P.cxpConsultar),
    cargar: () => import('./por-pagar').then((m) => m.PorPagar),
  },
  {
    ruta: 'pagos-proveedor',
    titulo: 'Pagos a proveedores',
    permiso: P.cxpAdministrar,
    condicion: con(P.cxpAdministrar),
    cargar: () => import('./pago-proveedor').then((m) => m.PagosProveedor),
  },
  {
    ruta: 'saldos-favor-proveedor',
    titulo: 'Saldos a favor de proveedores',
    permiso: P.cxpAdministrar,
    condicion: cualquiera(P.cxpAdministrar, P.cxpConsultar),
    cargar: () => import('./saldos-favor-proveedor').then((m) => m.SaldosFavorProveedor),
  },
  {
    ruta: 'estado-cuenta-proveedor',
    titulo: 'Estado de cuenta de proveedores',
    permiso: P.cxpAdministrar,
    condicion: cualquiera(P.cxpAdministrar, P.cxpConsultar),
    cargar: () => import('./estado-cuenta-proveedor').then((m) => m.EstadoDeCuentaProveedor),
  },
  {
    ruta: 'estado-cuenta',
    titulo: 'Estado de cuenta',
    permiso: P.abono,
    condicion: cualquiera(P.credito, P.abono),
    cargar: () => import('./estado-cuenta').then((m) => m.EstadoDeCuenta),
  },
  {
    ruta: 'abonos',
    titulo: 'Abonos',
    permiso: P.abono,
    condicion: con(P.abono),
    cargar: () => import('./abonos').then((m) => m.Abonos),
  },
  {
    ruta: 'saldos-favor',
    titulo: 'Saldos a favor',
    permiso: P.abono,
    condicion: con(P.abono),
    cargar: () => import('./saldos-favor').then((m) => m.SaldosFavor),
  },
  {
    ruta: 'saldos-iniciales',
    titulo: 'Saldos iniciales',
    permiso: P.saldoInicial,
    condicion: con(P.saldoInicial),
    cargar: () => import('./saldos-iniciales').then((m) => m.SaldosIniciales),
  },
];

const SUBSECCIONES: readonly DatosDeSubseccion[] = PANTALLAS_FIN.map((p) => ({
  ruta: p.ruta,
  titulo: p.titulo,
  permiso: p.permiso,
  condicion: p.condicion,
}));

/**
 * Rutas de FIN (IT-038), detrás de la bandera `fin`: apagada, `canMatch` falla y `/credito` sigue siendo la pantalla pendiente.
 * La sección pide además que el tipo de esta PC admita el módulo (`modulosDeLaPc`): lo decide `guardiaDeSeccion`. Cada
 * subsección lleva su permiso.
 */
export const rutasFin: Routes = [
  {
    path: 'credito',
    title: 'Crédito',
    canMatch: [coincideConBandera('fin')],
    canActivate: [guardiaDeSeccion(seccion)],
    loadComponent: cargarSeccion,
    data: { titulo: 'Crédito', subsecciones: SUBSECCIONES, raiz: '/credito' },
    children: PANTALLAS_FIN.map((p) => ({
      path: p.ruta,
      title: p.titulo,
      canActivate: [guardiaDeCondicion(p.condicion, 'fin', aSeccion)],
      loadComponent: p.cargar as Route['loadComponent'],
    })),
  },
];
