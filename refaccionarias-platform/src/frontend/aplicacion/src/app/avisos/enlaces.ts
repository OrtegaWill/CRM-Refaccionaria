import { InjectionToken, inject } from '@angular/core';
import type { EnlaceDeAviso } from '@nucleo/avisos';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { moduloAdmitido, tienePermiso } from '@nucleo/sesion/permisos';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import { PERMISOS_CRM, puedeLeerCrm } from '../crm/permisos';

/**
 * Tipo de enlace (opaco para CORE) → ruta de la pantalla de origen, o `null` si hoy no se puede mostrar. Lo agrega cada
 * módulo emisor al publicar.
 */
export type MapaDeEnlaces = Readonly<Record<string, (id: string) => string | null>>;

const MODULO_CRM = 'crm';

/**
 * Enlaces de los avisos de CRM (IT-634; SPEC-CRM-002 §6.7, AC-CRM-08). Cada uno exige lo mismo que la subsección de
 * destino: bandera `crm`, módulo admitido en la PC y el permiso de la subsección (decidido al mostrar el aviso, no al
 * armar el mapa). Sin eso, o con un tipo desconocido, el aviso se ve sin enlace (SPEC-CORE-003 §6.3).
 */
export const RUTAS_DE_ENLACE = new InjectionToken<MapaDeEnlaces>('RUTAS_DE_ENLACE_DE_AVISOS', {
  providedIn: 'root',
  factory: () => {
    const entorno = inject(ENTORNO);
    const sesion = inject(SesionServicio);
    const alcanza = (ok: (permisos: readonly PermisoConcedido[]) => boolean) => (): boolean =>
      entorno.banderas?.crm === true &&
      sesion.permisosListos() &&
      moduloAdmitido(sesion.modulosDeLaPc(), MODULO_CRM) &&
      ok(sesion.permisos());
    const ruta = (base: string, permite: () => boolean) => (id: string) =>
      permite() ? `${base}?id=${encodeURIComponent(id)}` : null;
    return {
      'crm.tarea': ruta('/seguimiento/tareas', alcanza(puedeLeerCrm)),
      'crm.oportunidad': ruta(
        '/seguimiento/oportunidades',
        alcanza((permisos) => tienePermiso(permisos, PERMISOS_CRM.administrarOportunidades)),
      ),
    };
  },
});

export function rutaDeEnlace(enlace: EnlaceDeAviso | null, mapa: MapaDeEnlaces): string | null {
  if (!enlace || !Object.hasOwn(mapa, enlace.tipo)) return null;
  return mapa[enlace.tipo](enlace.id);
}
