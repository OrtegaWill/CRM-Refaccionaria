import { Injector, inject } from '@angular/core';
import { Route, Router, Routes } from '@angular/router';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import { DATOS_SECCIONES, DatosSeccion } from '../cascaron/secciones';
import { coincideConBandera, guardiaDeCondicion, guardiaDeSeccion } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { PERMISOS_INV as P, con, cualquiera, todos } from './permisos';

type Condicion = (permisos: readonly PermisoConcedido[]) => boolean;

/** Salir con una captura a medias pregunta (la sesión terminada no pregunta). */
const preguntarAlSalir: NonNullable<Route['canDeactivate']> = [
  () => {
    const injector = inject(Injector);
    return import('./captura-sesion').then((m) => m.permitirSalida(injector));
  },
];

const seccion = DATOS_SECCIONES.find((s) => s.id === 'existencias') as DatosSeccion;
const aSeccion = (router: Router) => router.parseUrl('/existencias');
const cargarSeccion = () => import('../ter-cat/seccion').then((m) => m.SeccionConSubsecciones);

interface Pantalla {
  readonly ruta: string;
  readonly titulo: string;
  readonly permiso: string;
  readonly condicion: Condicion;
  readonly cargar: () => Promise<unknown>;
  readonly alSalir?: Route['canDeactivate'];
}

/** Las pantallas de INV con el permiso que las habilita (IT-030). Lo que revela costos pide `cat.costo.consultar`. */
const PANTALLAS: readonly Pantalla[] = [
  {
    ruta: 'saldos',
    titulo: 'Existencias',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./existencias').then((m) => m.Existencias),
  },
  {
    ruta: 'verificacion',
    titulo: 'Verificación de saldos',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./verificacion').then((m) => m.Verificacion),
  },
  {
    ruta: 'reservas',
    titulo: 'Reservas',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./reservas').then((m) => m.Reservas),
  },
  {
    ruta: 'negativos',
    titulo: 'Negativos pendientes',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./negativos').then((m) => m.Negativos),
  },
  {
    ruta: 'valuacion',
    titulo: 'Valuación',
    permiso: P.costo,
    condicion: con(P.costo),
    cargar: () => import('./valuacion').then((m) => m.Valuacion),
  },
  {
    ruta: 'almacenes',
    titulo: 'Almacenes',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./almacenes').then((m) => m.Almacenes),
  },
  {
    ruta: 'apertura',
    titulo: 'Existencia inicial',
    permiso: P.registrar,
    // El costo de cada entrada es obligatorio y escribirlo exige el permiso de costos.
    condicion: todos(P.registrar, P.costo),
    cargar: () => import('./apertura').then((m) => m.Apertura),
    alSalir: preguntarAlSalir,
  },
  {
    ruta: 'conteos',
    titulo: 'Conteos',
    permiso: P.contar,
    condicion: cualquiera(P.contar, P.autorizarAjuste),
    cargar: () => import('./conteos').then((m) => m.Conteos),
  },
  {
    ruta: 'ajustes',
    titulo: 'Ajustes y mermas',
    permiso: P.solicitarAjuste,
    condicion: cualquiera(P.solicitarAjuste, P.autorizarAjuste),
    cargar: () => import('./ajustes').then((m) => m.Ajustes),
  },
  {
    ruta: 'traspasos',
    titulo: 'Traspasos',
    permiso: P.solicitarTraspaso,
    condicion: cualquiera(P.solicitarTraspaso, P.autorizarTraspaso, P.recibirTraspaso),
    cargar: () => import('./traspasos').then((m) => m.Traspasos),
  },
  {
    ruta: 'solicitudes-red',
    titulo: 'Solicitudes a sucursales',
    permiso: P.solicitarTraspaso,
    condicion: cualquiera(P.solicitarTraspaso, P.autorizarTraspaso, P.recibirTraspaso),
    cargar: () => import('./solicitud-red').then((m) => m.SolicitudesRed),
  },
  {
    ruta: 'traspasos-red',
    titulo: 'Traspasos a sucursal',
    permiso: P.solicitarTraspaso,
    condicion: cualquiera(P.solicitarTraspaso, P.autorizarTraspaso, P.recibirTraspaso),
    cargar: () => import('./traspaso-red').then((m) => m.TraspasosRed),
  },
  {
    ruta: 'recepcion-red',
    titulo: 'Traspasos por recibir',
    permiso: P.recibirTraspaso,
    condicion: con(P.recibirTraspaso),
    cargar: () => import('./recepcion-red').then((m) => m.RecepcionRed),
  },
  {
    ruta: 'cierre-red',
    titulo: 'Seguimiento de traspasos a sucursal',
    permiso: P.solicitarTraspaso,
    condicion: cualquiera(P.solicitarTraspaso, P.autorizarTraspaso),
    cargar: () => import('./cierre-red').then((m) => m.CierreRed),
  },
  {
    ruta: 'existencia-red',
    titulo: 'Existencia en otras sucursales',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./existencia-red').then((m) => m.ExistenciaRed),
  },
  {
    ruta: 'minimos',
    titulo: 'Mínimos y máximos',
    permiso: P.registrar,
    condicion: con(P.registrar),
    cargar: () => import('./minimos').then((m) => m.Minimos),
  },
  {
    ruta: 'resurtido',
    titulo: 'Resurtido',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./resurtido').then((m) => m.Resurtido),
  },
  {
    ruta: 'sin-movimiento',
    titulo: 'Sin movimiento',
    permiso: P.consultar,
    condicion: con(P.consultar),
    cargar: () => import('./sin-movimiento').then((m) => m.SinMovimiento),
  },
];

/** Las pestañas del prototipo: existencias, ajustes, traspasos, conteos y resurtido. */
const PRINCIPALES: readonly string[] = ['saldos', 'ajustes', 'traspasos', 'conteos', 'resurtido'];

const SUBSECCIONES: readonly DatosDeSubseccion[] = PANTALLAS.map((p) => ({
  ruta: p.ruta,
  titulo: p.titulo,
  permiso: p.permiso,
  condicion: p.condicion,
}));

const hija = (p: Pantalla): Route => ({
  path: p.ruta,
  title: p.titulo,
  canActivate: [guardiaDeCondicion(p.condicion, 'inv', aSeccion)],
  canDeactivate: p.alSalir,
  loadComponent: p.cargar as Route['loadComponent'],
});

/**
 * Rutas de INV (IT-030), detrás de la bandera `inv`: apagada, `canMatch` falla y `/existencias` sigue siendo la
 * pantalla pendiente de siempre. La sección pide además que el tipo de esta PC admita el módulo (`modulosDeLaPc`,
 * IT-029 C4): lo decide `guardiaDeSeccion`. Cada subsección lleva su permiso.
 */
export const rutasInv: Routes = [
  {
    path: 'existencias',
    title: 'Existencias',
    canMatch: [coincideConBandera('inv')],
    canActivate: [guardiaDeSeccion(seccion)],
    loadComponent: cargarSeccion,
    data: {
      titulo: 'Existencias',
      subsecciones: SUBSECCIONES,
      raiz: '/existencias',
      // Diseño 2026-12 (prototipo): estas como pestañas; las demás, en «Más opciones».
      principales: PRINCIPALES,
    },
    children: [
      ...PANTALLAS.map(hija),
      {
        path: 'conteos/:id',
        title: 'Conteo',
        canActivate: [guardiaDeCondicion(cualquiera(P.contar, P.autorizarAjuste), 'inv', aSeccion)],
        canDeactivate: preguntarAlSalir,
        loadComponent: () => import('./conteo-detalle').then((m) => m.ConteoDetalle),
      },
    ],
  },
];
