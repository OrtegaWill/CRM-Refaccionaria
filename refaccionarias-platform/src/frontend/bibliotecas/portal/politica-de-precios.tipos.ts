/**
 * Contrato de la política de precios del portal (SPEC-CAT-002 §5 y §6; SPEC-SYN-003 §6 «Política de precios»; IT-708). Los
 * nombres se copian del servidor, no se suponen (L4): `PoliticaDePrecioSucursalDto` y `PeticionDePoliticaDePrecioSucursal`
 * en `Catalogo.Aplicacion/PreciosDeSucursal.cs` (IT-702); `PrecioDeSucursalConocidoDto`, `ListaDePrecioDelPortalDto` y
 * `CategoriaDelPortalDto` en `PreciosDeSucursalEnElCentral.cs`, y `PrecioFueraDePoliticaDto` (IT-703). Sin costo.
 */

/** Un elemento de `GET /cat/politicas-precio-sucursal`. `categoriaId` nulo: la política de toda la lista. */
export interface PoliticaDePrecioSucursal {
  readonly id: string;
  readonly listaPrecioId: string;
  readonly categoriaId: string | null;
  readonly variacionMinPct: number;
  readonly variacionMaxPct: number;
  readonly activa: boolean;
  readonly vigenteDesde: string;
  readonly version: number;
}

export interface Pagina<T> {
  readonly datos: readonly T[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

/** Alta por `PUT`: mínimo y máximo obligatorios, sin `version` (DP-26: sin valores por omisión). */
export interface AltaDePolitica {
  readonly listaPrecioId: string;
  readonly categoriaId?: string;
  readonly variacionMinPct: number;
  readonly variacionMaxPct: number;
  readonly activa?: boolean;
  readonly vigenteDesde?: string;
}

/** Cambio por `PUT`: la llave (lista y categoría), `version` y solo lo que cambió. */
export interface CambioDePolitica {
  readonly listaPrecioId: string;
  readonly categoriaId?: string;
  readonly version: number;
  readonly variacionMinPct?: number;
  readonly variacionMaxPct?: number;
  readonly activa?: boolean;
  readonly vigenteDesde?: string;
}

export interface FiltroDePoliticas {
  readonly empresaId?: string;
  readonly listaPrecioId?: string;
  readonly pagina: number;
  readonly tamano: number;
}

export interface ConceptoDePrecio {
  readonly codigo: string;
  readonly nombre: string;
}

/** Un precio de sucursal tal como lo conoce el central (`GET /cat/precios-sucursal`). */
export interface PrecioDeSucursalConocido {
  readonly id: string;
  readonly sucursalId: string;
  readonly conceptoId: string;
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string | null;
  readonly estado: string;
  readonly motivo: string;
  readonly concepto: ConceptoDePrecio;
  readonly conocidoEn: string;
}

export type MotivoFueraDePolitica = 'sinPolitica' | 'sinPrecioEmpresa' | 'fueraDeRango';

export interface RangoDePrecio {
  readonly minimo: number;
  readonly maximo: number;
}

/** Con `fueraDePolitica=true`: la forma de la ruta de la sucursal. `precioEmpresa` y `rango` nulos si no hay de dónde. */
export interface PrecioFueraDePolitica {
  readonly id: string;
  readonly conceptoId: string;
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string | null;
  readonly evaluadoEn: string;
  readonly precioEmpresa: number | null;
  readonly rango: RangoDePrecio | null;
  readonly motivo: MotivoFueraDePolitica | string;
  readonly concepto: ConceptoDePrecio;
}

export interface FiltroDePrecios {
  readonly empresaId?: string;
  /** Obligatoria: sin ella no se pide nada. */
  readonly sucursalId: string;
  readonly pagina: number;
  readonly tamano: number;
}

export interface ListaDePrecio {
  readonly id: string;
  readonly nombre: string;
  readonly activa: boolean;
}

export interface CategoriaDePrecio {
  readonly id: string;
  readonly nombre: string;
  readonly padreId: string | null;
}

/** Textos de la pantalla (la ficha no admite tocar `portal.mensajes.ts`). */
export const TEXTO_BORRADOR =
  'Los cambios quedan en el borrador; llegan a las sucursales cuando se publique una versión';
export const TEXTO_CATEGORIA_GANA =
  'Si una categoría tiene su propia política, la de la categoría gana sobre la de la lista, como en la sucursal.';
export const MOTIVOS_FUERA_DE_POLITICA: Readonly<Record<string, string>> = {
  sinPolitica: 'Sin política de la empresa para esta lista',
  sinPrecioEmpresa: 'Sin precio de la empresa del que sacar el rango',
  fueraDeRango: 'Fuera del rango de la política',
};
export const MENSAJE_POLITICA_SOLO_LECTURA =
  'No tienes permiso para cambiar la política de precios: la vista queda en solo lectura.';
export const MENSAJE_POLITICA_SIN_CONFIRMAR =
  'No se confirmó si la política quedó guardada. Revisa la lista antes de repetir el cambio.';
export const MENSAJE_POLITICA_SIN_CAMBIOS = 'No hay cambios que guardar.';
export const MENSAJE_POLITICA_GUARDADA = 'La política quedó guardada en el borrador.';
export const MENSAJE_ELIGE_SUCURSAL = 'Elige la sucursal.';
export const MENSAJE_ELIGE_LISTA = 'Elige la lista.';
export const MENSAJE_PORCENTAJE_OBLIGATORIO = 'Escribe el porcentaje: no hay valor por omisión.';
export const MENSAJE_PORCENTAJE_FORMATO =
  'Escribe un porcentaje con punto decimal y hasta cuatro decimales (puede ser negativo).';
export const MENSAJE_MINIMO_BAJO = 'La variación mínima no baja de -100 %.';
export const MENSAJE_MINIMO_MAYOR = 'La variación mínima no puede pasar de la máxima.';
export const MENSAJE_FECHA_FORMATO = 'Usa AAAA-MM-DD o AAAA-MM-DD HH:mm.';
