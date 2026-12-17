/**
 * Versiones y diferencias del borrador en el portal, solo lectura (IT-706; `RutasDeVersionesDelPortal` de IT-688). El
 * servidor aplica alcance, permiso y costo: lo que no viene no se muestra.
 */
export type AmbitoDeVersion = 'empresa' | 'automotriz';
export type EstadoEnSucursal = 'activa' | 'rechazada' | 'en_espera';

export interface VersionDelPortal {
  readonly numero: number;
  readonly nota: string;
  readonly tamano: number;
  readonly restauradaDe: number | null;
  readonly publicadaEn: string;
  readonly publicadaPor: string;
}

export interface PaginaDeVersiones {
  readonly datos: readonly VersionDelPortal[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

export interface FiltroDeVersiones {
  readonly empresaId?: string;
  readonly ambito?: string;
  readonly pagina: number;
  readonly tamano: number;
}

export interface SeccionDeDiferencias {
  readonly seccion: string;
  readonly resumen: { readonly altas: number; readonly cambios: number; readonly bajas: number };
}

export interface FaltanteDelBorrador {
  readonly campo: string;
  readonly mensaje: string;
}

export interface ConceptoDeDiferencia {
  readonly id: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly estado: string;
  /** Solo con el permiso de costo; si falta, no se muestra nada. */
  readonly costoReferencia?: number;
}

export interface PrecioQueCambia {
  readonly conceptoId: string;
  /** El servidor real lo trae (D1 resuelta en IT-688); si falta, se muestra el identificador. */
  readonly concepto?: { readonly codigo: string; readonly nombre: string } | null;
  readonly listaPrecioId: string;
  readonly anterior: number | null;
  readonly nuevo: number | null;
  /** Porcentaje (12.5 es 12.5 %), no fracción. */
  readonly variacionPct: number | null;
  readonly vigenteDesde: string | null;
}

export interface LimitesDePolitica {
  readonly min: number;
  readonly max: number;
  readonly activa: boolean;
}

export interface PoliticaQueCambia {
  readonly listaPrecioId: string;
  readonly categoriaId: string | null;
  readonly antes: LimitesDePolitica | null;
  readonly despues: LimitesDePolitica | null;
  readonly vigenteDesde: string;
}

export interface DiferenciasDeCatalogo {
  readonly conceptosNuevos: readonly ConceptoDeDiferencia[];
  readonly conceptosDesactivados: readonly ConceptoDeDiferencia[];
  readonly precios: readonly PrecioQueCambia[];
  readonly politicas: readonly PoliticaQueCambia[];
  /** Fracción de 0 a 1, no porcentaje. */
  readonly proporcionDePreciosQueCambian: number;
  readonly pagina: {
    readonly pagina: number;
    readonly tamano: number;
    readonly totalConceptosNuevos: number;
    readonly totalConceptosDesactivados: number;
    readonly totalPrecios: number;
  };
}

export interface DiferenciasDelBorrador {
  readonly ambito: string;
  readonly empresaId: string;
  readonly huellaDelBorrador: string | null;
  readonly base: { readonly numero: number; readonly publicadaEn: string } | null;
  readonly secciones: readonly SeccionDeDiferencias[];
  readonly faltantes: readonly FaltanteDelBorrador[];
  readonly cat?: DiferenciasDeCatalogo;
}

export interface VersionEnSucursal {
  readonly sucursalId: string;
  readonly nombre: string;
  readonly estado: EstadoEnSucursal | null;
  readonly motivo: string | null;
  readonly actualizadoEn: string | null;
}

export interface SucursalesDeVersion {
  readonly ambito: string;
  readonly numero: number;
  readonly elementos: readonly VersionEnSucursal[];
}

/** Textos de la pantalla, copiados a propósito (L4); `portal.mensajes.ts` no se toca en esta ficha. */
export const AMBITOS_DE_VERSION: Readonly<Record<AmbitoDeVersion, string>> = {
  empresa: 'Empresa',
  automotriz: 'Automotriz',
};

export const SECCIONES_DE_VERSION: Readonly<Record<string, string>> = {
  cat: 'Catálogo comercial',
};

export const MENSAJE_VERSIONES_SIN_PERMISO =
  'No tienes permiso para ver las versiones. Pídelo al administrador.';
export const MENSAJE_VERSION_NO_EXISTE = 'Ya no existe o no está a tu alcance.';
export const MENSAJE_DIFERENCIAS_SIN_PERMISO =
  'No tienes permiso para ver qué cambia. Pídelo al administrador.';

export function textoDeEstadoEnSucursal(s: VersionEnSucursal): string {
  switch (s.estado) {
    case 'activa':
      return 'Activa';
    case 'rechazada':
      return s.motivo ? `Rechazada: ${s.motivo}` : 'Rechazada';
    case 'en_espera':
      return 'Esperando confirmación en la sucursal';
    default:
      return 'Sin noticias';
  }
}
