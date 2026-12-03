import { Injector, inject } from '@angular/core';
import { toObservable } from '@angular/core/rxjs-interop';
import { CanActivateFn, CanMatchFn, Router, UrlTree } from '@angular/router';
import { filter, firstValueFrom } from 'rxjs';
import { Banderas, ENTORNO, Entorno } from '@nucleo/configuracion/entorno';
import { TODOS_LOS_MODULOS } from '@nucleo/sesion/permisos';
import { moduloAdmitido, seccionVisible, tienePermiso } from '@nucleo/sesion/permisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import {
  DATOS_SECCIONES,
  DatosSeccion,
  moduloDeSeccion,
  prefijosDe,
  seccionHabilitada,
} from '../cascaron/secciones';

/**
 * Guardias de rutas por permiso (IT-017, alcance 7; pendiente del aprobador de IT-014). Ocultar un
 * enlace en el menú es comodidad: el servidor sigue siendo la autoridad. Estas guardias cierran el
 * otro lado, la dirección escrita a mano o guardada en favoritos.
 *
 * - `guardiaDeSeccion(seccion)`: la sección (`/venta`, `/administracion`…) se abre si la sesión tiene
 *   algún permiso de su módulo, con la misma regla que el riel (`seccionVisible`). Es el patrón de las
 *   secciones futuras: cada ruta nueva lleva su guardia con su entrada de `SECCIONES`.
 * - `guardiaDePermiso(permiso, bandera?)`: una subsección se abre con ese permiso exacto y, si se
 *   indica, con su bandera encendida.
 * Sin permiso se va a la primera sección disponible; si no hay ninguna, al inicio, donde el riel dice
 * que todavía no hay secciones para el usuario. Los permisos llegan después del inicio de sesión: la
 * guardia espera a que la consulta termine (bien o mal) antes de decidir.
 */

function permisosListos(sesion: SesionServicio, injector: Injector): Promise<unknown> {
  if (sesion.permisosListos()) return Promise.resolve();
  return firstValueFrom(toObservable(sesion.permisosListos, { injector }).pipe(filter(Boolean)));
}

/** Primera sección del riel que la sesión puede ver, distinta de la rechazada; si no hay, el inicio. */
export function destinoAlternativo(
  permisos: readonly PermisoConcedido[],
  router: Router,
  rutaRechazada: string,
  entorno: Pick<Entorno, 'banderas'>,
  modulos: readonly string[] = TODOS_LOS_MODULOS,
): UrlTree {
  const otra = DATOS_SECCIONES.find(
    (s) =>
      s.ruta !== rutaRechazada &&
      seccionHabilitada(s, entorno) &&
      seccionVisible(permisos, prefijosDe(s, entorno)) &&
      moduloAdmitido(modulos, moduloDeSeccion(s)),
  );
  return router.parseUrl(otra?.ruta ?? '/');
}

export function guardiaDeSeccion(seccion: DatosSeccion): CanActivateFn {
  return async () => {
    const sesion = inject(SesionServicio);
    const router = inject(Router);
    const entorno = inject(ENTORNO);
    const injector = inject(Injector);
    await permisosListos(sesion, injector);
    if (seccionVisible(sesion.permisos(), prefijosDe(seccion, entorno))) {
      // Con permiso pero en una PC cuyo tipo no admite el módulo: se dice, no se redirige en silencio (IT-029, C4).
      if (!moduloAdmitido(sesion.modulosDeLaPc(), moduloDeSeccion(seccion)))
        return router.createUrlTree(['/modulo-no-admitido'], {
          queryParams: { seccion: seccion.id },
        });
      return true;
    }
    return destinoAlternativo(
      sesion.permisos(),
      router,
      seccion.ruta,
      entorno,
      sesion.modulosDeLaPc(),
    );
  };
}

/**
 * `alternativa` dice a dónde ir sin permiso; por omisión, la primera sección disponible. Las
 * subsecciones de Administración vuelven a `/administracion`, que elige otra o muestra el estado vacío.
 */
export function guardiaDePermiso(
  permiso: string,
  bandera?: keyof Banderas,
  alternativa?: (router: Router) => UrlTree,
): CanActivateFn {
  return async () => {
    const sesion = inject(SesionServicio);
    const router = inject(Router);
    const entorno = inject(ENTORNO);
    const injector = inject(Injector);
    await permisosListos(sesion, injector);
    const habilitada = bandera === undefined || entorno.banderas?.[bandera] === true;
    if (habilitada && tienePermiso(sesion.permisos(), permiso)) return true;
    return alternativa
      ? alternativa(router)
      : destinoAlternativo(sesion.permisos(), router, '', entorno);
  };
}

/**
 * Como `guardiaDePermiso`, pero la subsección se abre con cualquier permiso que cumpla `condicion` (IT-020:
 * la bandeja de autorizaciones se abre con cualquier permiso de autorizar de cualquier módulo) y, si se
 * indica, con su bandera encendida.
 */
export function guardiaDeCondicion(
  condicion: (permisos: readonly PermisoConcedido[]) => boolean,
  bandera?: keyof Banderas,
  alternativa?: (router: Router) => UrlTree,
): CanActivateFn {
  return async () => {
    const sesion = inject(SesionServicio);
    const router = inject(Router);
    const entorno = inject(ENTORNO);
    const injector = inject(Injector);
    await permisosListos(sesion, injector);
    const habilitada = bandera === undefined || entorno.banderas?.[bandera] === true;
    if (habilitada && condicion(sesion.permisos())) return true;
    return alternativa
      ? alternativa(router)
      : destinoAlternativo(sesion.permisos(), router, '', entorno);
  };
}

/**
 * `canMatch` por bandera (IT-024): con la bandera apagada la ruta no coincide y sigue la siguiente, que es
 * la pantalla pendiente de siempre. Así, apagada, `/clientes` y `/catalogo` no cambian en nada.
 */
export function coincideConBandera(bandera: keyof Banderas): CanMatchFn {
  return () => inject(ENTORNO).banderas?.[bandera] === true;
}
