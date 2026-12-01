import { firstValueFrom, Observable } from 'rxjs';
import { errorUi } from '../administracion/administracion.errores';
import type { Resultado } from '../administracion/administracion.servicio';

/** Hace una petición y devuelve el valor o el error ya traducido; nunca lanza (como `AdministracionServicio`). */
export async function llamar<T>(peticion: Observable<T>): Promise<Resultado<T>> {
  try {
    return { ok: true, valor: await firstValueFrom(peticion) };
  } catch (e) {
    return { ok: false, error: errorUi(e) };
  }
}
