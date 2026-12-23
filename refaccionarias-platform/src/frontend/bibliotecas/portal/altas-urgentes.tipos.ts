/** Contrato de las altas urgentes del portal (`AltaUrgenteDto` en `Catalogo.Aplicacion/RevisionDeAltasUrgentes.cs`; IT-687). */
export interface PrecioDeAlta {
  readonly id: string;
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly vigenteDesde: string;
}

export interface ChoqueDeAlta {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  /** `codigo` o `codigoBarras`. */
  readonly por: string;
  readonly valor: string;
}

export interface AltaUrgente {
  readonly id: string;
  readonly empresaId: string;
  readonly sucursalId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly categoriaId: string | null;
  readonly categoriaNombre: string | null;
  readonly estado: string;
  /** `por_revisar`, `adoptado` o `unido`. */
  readonly revisionEstado: string;
  readonly revisionMotivo: string | null;
  readonly precio: PrecioDeAlta | null;
  readonly nota: string | null;
  readonly chocaCon: readonly ChoqueDeAlta[];
  readonly creadoEn: string;
  readonly version: number;
  /** Solo viene con `cat.costo.consultar` en esa sucursal: si falta, no se muestra nada. */
  readonly costoReferencia?: number;
}

export interface PaginaDeAltas {
  readonly datos: readonly AltaUrgente[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

export interface FiltroDeAltas {
  readonly empresaId?: string;
  readonly sucursalId?: string;
  readonly motivo?: string;
  readonly pagina: number;
  readonly tamano: number;
}

/** `POST /cat/altas-urgentes/{id}/adoptar` (IT-802): solo van los campos que cambiaron. */
export interface CuerpoDeAdopcion {
  readonly codigo?: string;
  readonly nombre?: string;
  readonly categoriaId?: string;
  readonly precio?: { readonly listaPrecioId?: string; readonly importe: number };
  readonly nota?: string;
}

/** `POST /cat/altas-urgentes/{id}/unir` (IT-802): el sustituto sale de `chocaCon`. */
export interface CuerpoDeUnion {
  readonly sustitutoId: string;
  readonly nota: string;
  readonly codigo?: string;
}

/** El concepto que responden adoptar y unir (200); la pantalla solo necesita saber que se resolvió. */
export interface ConceptoResuelto {
  readonly id: string;
  readonly [campo: string]: unknown;
}
