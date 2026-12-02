import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { DATOS_SUPERPOSICION } from '@ui';
import { ArchivosDeEntidad } from '../archivos/archivos-de-entidad';

export interface DatosDeImagenesDeConcepto {
  readonly conceptoId: string;
  /** Subir exige `cat.producto.administrar`; verlas, `cat.producto.consultar`. */
  readonly puedeSubir: boolean;
}

/** Entidad con la que CAT vincula las imágenes de un concepto en `/core/archivos` (SPEC-CORE-002 §5.1; DEC-125). */
export const ENTIDAD_DE_CONCEPTO = 'cat_concepto';

/** Imágenes de un producto (IT-029, C6; FR-CAT-002 en E1): JPG o PNG por `/core/archivos`. */
@Component({
  selector: 'app-concepto-imagenes',
  imports: [ArchivosDeEntidad],
  template: `
    <app-archivos-de-entidad
      [entidad]="entidad"
      [entidadId]="datos.conceptoId"
      titulo="Imágenes del producto"
      textoVacio="Todavía no hay imágenes de este producto."
      etiquetaCarga="Imagen del producto"
      [puedeSubir]="datos.puedeSubir"
      [soloImagenes]="true"
    />
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConceptoImagenes {
  protected readonly entidad = ENTIDAD_DE_CONCEPTO;
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeImagenesDeConcepto;
}
