import { Injector } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type {
  DecisionDeAutorizacion,
  SolicitudDeAutorizacion,
} from '@nucleo/autorizacion/autorizacion.tipos';
import { SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { DialogoDeAutorizacion } from './dialogo-autorizacion';

/** Abre el diálogo de autorización y espera la decisión. Esc, la X o el fondo equivalen a cancelar. */
export async function abrirDialogoDeAutorizacion(
  injector: Injector,
  solicitud: SolicitudDeAutorizacion,
): Promise<DecisionDeAutorizacion> {
  const superposicion = injector.get(SuperposicionServicio);
  const ref = superposicion.abrirDialogo<DecisionDeAutorizacion, SolicitudDeAutorizacion>(
    DialogoDeAutorizacion,
    { titulo: 'Se necesita autorización', datos: solicitud },
  );
  return (await firstValueFrom(ref.cerrado)) ?? { decision: 'cancelada' };
}

/** La autorización ya no sirve (422 `no_valida`): se ofrece volver a pedirla. */
export function ofrecerVolverAPedir(injector: Injector): Promise<boolean> {
  return confirmar(injector.get(SuperposicionServicio), {
    titulo: 'La autorización ya no sirve',
    mensaje:
      'La autorización venció, ya se usó o es de otra operación. ¿Quieres volver a pedirla para repetir la operación?',
    textoConfirmar: 'Volver a pedir',
  });
}
