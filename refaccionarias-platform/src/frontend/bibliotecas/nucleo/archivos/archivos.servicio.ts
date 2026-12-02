import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Resultado } from '../administracion/administracion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import { llamar } from '../control/llamar';
import type { ArchivoGuardado } from '../control/control.tipos';
import { CABECERA_IDEMPOTENCIA } from '../idempotencia/idempotencia';

/**
 * Reglas de carga del cliente (SPEC-CORE-002 §5.1, «valores de prueba» hasta que se definan los
 * definitivos): se validan aquí para no subir lo que el servidor rechazará con su 422, que sigue siendo
 * la autoridad.
 */
export const TIPOS_DE_ARCHIVO_PERMITIDOS: readonly string[] = [
  'image/jpeg',
  'image/png',
  'application/pdf',
];
/** Las imágenes de un producto: solo JPG o PNG (IT-029, C6). */
export const TIPOS_DE_IMAGEN_PERMITIDOS: readonly string[] = ['image/jpeg', 'image/png'];
export const TAMANO_MAXIMO_DE_ARCHIVO = 10 * 1024 * 1024;
export const MENSAJE_SOLO_IMAGENES = 'Solo se permiten imágenes JPG o PNG.';

export const MENSAJE_TIPO_NO_PERMITIDO = 'Solo se permiten imágenes JPG o PNG y documentos PDF.';
export const MENSAJE_ARCHIVO_GRANDE = 'El archivo pesa más de 10 MB. Elige uno más pequeño.';
export const MENSAJE_ARCHIVO_VACIO = 'El archivo está vacío.';

/** Por qué un archivo no se puede subir, o `null` si cumple las reglas del cliente. */
export function motivoDeRechazoDeArchivo(
  archivo: Pick<File, 'type' | 'size'>,
  soloImagenes = false,
): string | null {
  if (soloImagenes && !TIPOS_DE_IMAGEN_PERMITIDOS.includes(archivo.type))
    return MENSAJE_SOLO_IMAGENES;
  if (!TIPOS_DE_ARCHIVO_PERMITIDOS.includes(archivo.type)) return MENSAJE_TIPO_NO_PERMITIDO;
  if (archivo.size <= 0) return MENSAJE_ARCHIVO_VACIO;
  if (archivo.size > TAMANO_MAXIMO_DE_ARCHIVO) return MENSAJE_ARCHIVO_GRANDE;
  return null;
}

/**
 * Cliente de `/core/archivos` (IT-020, alcance 10): carga multiparte (`archivo`, `entidad`,
 * `entidadId`), lista de metadatos y descarga. El permiso es el de la entidad vinculada; no hay
 * sobrescritura (CP-CORE-55).
 */
@Injectable({ providedIn: 'root' })
export class ArchivosServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/core/archivos`;
  }

  subir(
    archivo: File,
    entidad: string,
    entidadId: string,
    claveIdempotencia: string,
  ): Promise<Resultado<ArchivoGuardado>> {
    const formulario = new FormData();
    formulario.append('archivo', archivo, archivo.name);
    formulario.append('entidad', entidad);
    formulario.append('entidadId', entidadId);
    return llamar(
      this.http.post<ArchivoGuardado>(this.base, formulario, {
        headers: { [CABECERA_IDEMPOTENCIA]: claveIdempotencia },
      }),
    );
  }

  listar(entidad: string, entidadId: string): Promise<Resultado<readonly ArchivoGuardado[]>> {
    const params = new HttpParams().set('entidad', entidad).set('entidadId', entidadId);
    return llamar(this.http.get<readonly ArchivoGuardado[]>(this.base, { params }));
  }

  descargar(id: string): Promise<Resultado<Blob>> {
    return llamar(this.http.get(`${this.base}/${id}`, { responseType: 'blob' }));
  }
}
