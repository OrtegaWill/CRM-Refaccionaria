import { Injector, inject } from '@angular/core';
import { Route, Router, Routes } from '@angular/router';
import type { Banderas } from '@nucleo/configuracion/entorno';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import { DATOS_SECCIONES, DatosSeccion } from '../cascaron/secciones';
import { PERMISOS_FIS as F } from '../fiscal/permisos';
import { coincideConBandera, guardiaDeCondicion, guardiaDeSeccion } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { PERMISOS_VEN as P, con, cualquiera, todos } from './permisos';

const seccion = (id: string) => DATOS_SECCIONES.find((s) => s.id === id) as DatosSeccion;
const cargarSeccion = () => import('../ter-cat/seccion').then((m) => m.SeccionConSubsecciones);

interface Pantalla {
  readonly ruta: string;
  readonly titulo: string;
  readonly permiso: string;
  readonly condicion: (permisos: readonly PermisoConcedido[]) => boolean;
  readonly cargar: () => Promise<unknown>;
  /** Si viene, la pantalla solo existe con esa bandera encendida además de `venPos` (IT-049). */
  readonly bandera?: keyof Banderas;
}

const PANTALLAS_VENTAS: readonly Pantalla[] = [
  {
    ruta: 'documentos',
    titulo: 'Documentos',
    permiso: P.vender,
    condicion: cualquiera(P.vender, P.consultarVentas),
    cargar: () => import('./documentos').then((m) => m.Documentos),
  },
  {
    ruta: 'cotizaciones',
    titulo: 'Cotizaciones',
    permiso: P.cotizar,
    condicion: cualquiera(P.cotizar, P.cotizacionesTodas),
    bandera: 'cotizaciones',
    cargar: () => import('./cotizaciones').then((m) => m.Cotizaciones),
  },
  {
    ruta: 'anticipos',
    titulo: 'Anticipos',
    permiso: P.anticipo,
    condicion: con(P.anticipo),
    bandera: 'anticipos',
    cargar: () => import('./anticipos').then((m) => m.Anticipos),
  },
  {
    ruta: 'devoluciones',
    titulo: 'Devoluciones',
    permiso: P.devolver,
    condicion: cualquiera(P.devolver, P.consultarVentas),
    bandera: 'devoluciones',
    cargar: () => import('./devoluciones').then((m) => m.Devoluciones),
  },
  {
    ruta: 'en-espera',
    titulo: 'En espera',
    permiso: P.vender,
    condicion: con(P.vender),
    cargar: () => import('./en-espera').then((m) => m.EnEspera),
  },
  {
    ruta: 'reglas',
    titulo: 'Reglas de descuento',
    permiso: P.reglas,
    condicion: con(P.reglas),
    cargar: () => import('./reglas').then((m) => m.Reglas),
  },
  {
    ruta: 'facturas',
    titulo: 'Facturas',
    permiso: F.consultar,
    condicion: con(F.consultar),
    bandera: 'fis',
    cargar: () => import('../fiscal/facturas').then((m) => m.Facturas),
  },
  {
    // SPEC-VEN-004 §5 (IT-621). D3: pide rep.ventas.consultar para no ocultar consumos de otros vendedores.
    ruta: 'factura-consolidada',
    titulo: 'Factura consolidada',
    permiso: F.emitir,
    condicion: todos(F.emitir, F.consultar, P.consultarVentas),
    bandera: 'fis',
    cargar: () => import('../fiscal/factura-consolidada').then((m) => m.FacturaConsolidada),
  },
];

const PANTALLAS_CAJA: readonly Pantalla[] = [
  {
    ruta: 'turno',
    titulo: 'Mi turno',
    permiso: P.abrirTurno,
    condicion: cualquiera(P.abrirTurno, P.movimiento, P.corte),
    cargar: () => import('./turno-actual').then((m) => m.TurnoActual),
  },
  {
    ruta: 'pendientes',
    titulo: 'Pendientes de cobro',
    permiso: P.cobrar,
    condicion: con(P.cobrar),
    cargar: () => import('./pendientes').then((m) => m.Pendientes),
  },
  {
    ruta: 'turnos',
    titulo: 'Turnos',
    permiso: P.abrirTurno,
    condicion: cualquiera(P.abrirTurno, P.corte, P.autorizarDiferencia, P.consultarCaja, P.reabrir),
    cargar: () => import('./turnos').then((m) => m.Turnos),
  },
  {
    ruta: 'cajas',
    titulo: 'Cajas',
    permiso: P.cajas,
    condicion: con(P.cajas),
    cargar: () => import('./cajas').then((m) => m.Cajas),
  },
];

const subsecciones = (ps: readonly Pantalla[]): readonly DatosDeSubseccion[] =>
  ps.map((p) => ({
    ruta: p.ruta,
    titulo: p.titulo,
    permiso: p.permiso,
    condicion: p.condicion,
    bandera: p.bandera,
  }));

const hija =
  (raiz: string) =>
  (p: Pantalla): Route => ({
    path: p.ruta,
    title: p.titulo,
    canActivate: [
      guardiaDeCondicion(p.condicion, 'venPos', (r: Router) => r.parseUrl(raiz)),
      ...(p.bandera
        ? [
            guardiaDeCondicion(
              () => true,
              p.bandera,
              (r: Router) => r.parseUrl(raiz),
            ),
          ]
        : []),
    ],
    loadComponent: p.cargar as Route['loadComponent'],
  });

const unaSeccion = (
  id: string,
  raiz: string,
  titulo: string,
  ps: readonly Pantalla[],
  principales?: readonly string[],
): Route => ({
  path: raiz.slice(1),
  title: titulo,
  canMatch: [coincideConBandera('venPos')],
  canActivate: [guardiaDeSeccion(seccion(id))],
  loadComponent: cargarSeccion,
  data: { titulo, subsecciones: subsecciones(ps), raiz, ...(principales ? { principales } : {}) },
  children: ps.map(hija(raiz)),
});

/**
 * Rutas de VEN y POS (IT-033), detrás de la bandera `venPos`: apagada, `canMatch` falla y `/venta`, `/ventas` y `/caja` siguen
 * siendo la pantalla pendiente de siempre. La sección pide además que el tipo de esta PC admita el módulo (`modulosDeLaPc`,
 * IT-029 C4): lo decide `guardiaDeSeccion`. Cada pantalla lleva su permiso; sin él, la acción no aparece.
 */
export const rutasVenPos: Routes = [
  {
    path: 'venta',
    title: 'Venta',
    canMatch: [coincideConBandera('venPos')],
    canActivate: [
      guardiaDeSeccion(seccion('venta')),
      guardiaDeCondicion(cualquiera(P.vender, P.cotizar), 'venPos', (r: Router) => r.parseUrl('/')),
    ],
    // Salir con una venta a medias pregunta (la sesión terminada no pregunta).
    canDeactivate: [
      () => {
        const injector = inject(Injector);
        return import('../inventarios/captura-sesion').then((m) => m.permitirSalida(injector));
      },
    ],
    loadComponent: () => import('./venta-mostrador').then((m) => m.VentaMostrador),
    data: { titulo: 'Venta' },
  },
  // Diseño 2026-12: como en el prototipo, cuatro pestañas y lo demás en «Más opciones».
  unaSeccion('ventas', '/ventas', 'Ventas', PANTALLAS_VENTAS, [
    'documentos',
    'cotizaciones',
    'devoluciones',
    'facturas',
  ]),
  unaSeccion('caja', '/caja', 'Caja', PANTALLAS_CAJA),
];
