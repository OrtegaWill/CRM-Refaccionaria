import type { TonoInsignia } from '@ui';
import type {
  AlternativaDeFicha,
  Compatibilidad,
  DescripcionDeConfiguracion,
  Disponibilidad,
  Ficha,
  Resultado,
  TipoOpcion,
} from '@nucleo/automotriz';
import type { ContextoDeBusqueda } from '@nucleo/ventas';

/** Cómo se presenta cada estado de compatibilidad. Siempre con texto: nunca solo color (criterio 1, diseno-interfaz §9). */
export interface PresentacionDeCompatibilidad {
  readonly texto: string;
  readonly tono: TonoInsignia;
  readonly ayuda: string;
}

/**
 * «Aplica», «verificar» y «sin aplicación» son tres cosas distintas (BR-AUT-001, BR-AUT-007): «verificar» es una
 * aplicación **sin revisar**; «sin aplicación» no está en la tabla de aplicaciones y no se presenta como compatible.
 * `sinVehiculo` no dice nada: sin vehículo en contexto no hay compatibilidad que afirmar.
 */
export function presentarCompatibilidad(c: Compatibilidad): PresentacionDeCompatibilidad {
  switch (c) {
    case 'aplica':
      return {
        texto: 'Aplica',
        tono: 'correcto',
        ayuda: 'Aplicación revisada para este vehículo.',
      };
    case 'verificar':
      return {
        texto: 'Verificar',
        tono: 'advertencia',
        ayuda: 'Aplicación sin revisar: confirma que sirve antes de prometerla.',
      };
    case 'sinAplicacion':
      return {
        texto: 'Sin aplicación',
        tono: 'peligro',
        ayuda: 'No hay aplicación para este vehículo: no se presenta como compatible. Cotiza.',
      };
    default:
      // `sinVehiculo` o un valor que no conocemos: nunca queda en blanco ni se presenta como compatible.
      return {
        texto: 'Sin dato',
        tono: 'neutra',
        ayuda: 'No hay dato de compatibilidad: elige un vehículo para evaluarla.',
      };
  }
}

export const ETIQUETA_DE_OPCION: Readonly<Record<TipoOpcion, string>> = {
  original: 'Original',
  equivalente: 'Equivalente',
  generica: 'Genérica',
};

/** Un valor de catálogo (`noAplica`, `delantera`) en palabras; un valor que no conocemos se muestra sin inventarle nombre. */
export function etiquetaDeValor(valor: string | null | undefined): string {
  if (!valor) return '';
  const t = valor
    .replace(/([a-z])([A-Z])/g, '$1 $2')
    .replace(/_/g, ' ')
    .toLowerCase();
  return t.charAt(0).toUpperCase() + t.slice(1);
}

/** «Marca Modelo año · motor»; sin motor lo dice, no lo rellena (BR-AUT-002). */
export function describirVehiculo(
  c: Pick<DescripcionDeConfiguracion, 'marca' | 'modelo' | 'anio' | 'motor'>,
): string {
  return `${c.marca} ${c.modelo} ${c.anio} · ${c.motor ? `motor ${c.motor}` : 'sin motor registrado'}`;
}

export const TIPO_DE_CONTEXTO = 'aut.configuracion';
const LARGO_DE_CONTEXTO = 200;

/**
 * El vehículo como contexto de la cotización (SPEC-AUT-001, D-13): «Vehículo: marca modelo año · motor X», sin placa, serie
 * ni datos del cliente; sin saltos de línea ni caracteres de control y recortado a 200.
 */
export function contextoDeVehiculo(
  configuracionId: string,
  descripcion: string,
): ContextoDeBusqueda {
  const limpio = `Vehículo: ${descripcion}`.replace(/\p{Cc}+/gu, ' ');
  // Recorte sin partir un par suplente.
  const corto = limpio.slice(0, LARGO_DE_CONTEXTO).replace(/[\uD800-\uDBFF]$/, '');
  return { tipo: TIPO_DE_CONTEXTO, id: configuracionId, texto: corto.trim() };
}

/** `¿Hay existencia que prometer?`: solo una cantidad mayor que cero la promete. */
export const hayExistencia = (n: number | undefined | null): n is number =>
  typeof n === 'number' && n > 0;

/**
 * Sin existencia no hay precio ni promesa: la acción es cotizar (BR-AUT-006, criterio 3). El precio de un resultado se
 * muestra solo si hay existencia visible mayor que cero, aunque el servidor lo mandara.
 */
export function precioVisible(r: { existencia?: number; precio?: number }): number | null {
  return hayExistencia(r.existencia) && typeof r.precio === 'number' ? r.precio : null;
}

export type AccionDeParte = 'vender' | 'cotizar';

/** La acción de un renglón: vender solo con existencia; en cualquier otro caso, cotizar. */
export const accionDeResultado = (r: Resultado | AlternativaDeFicha): AccionDeParte =>
  hayExistencia(r.existencia) ? 'vender' : 'cotizar';

/** Lo disponible en palabras (DEC-130: `existencia` es existencia menos reservado); vacía si el usuario no tiene permiso de verla (el campo no viene). */
export function textoDeExistencia(n: number | undefined): string {
  if (n === undefined || n === null) return '';
  return n > 0 ? `Disponible: ${n}` : 'Sin existencia disponible';
}

/**
 * La ficha solo promete precio si el servidor dice «vender» **y** la disponibilidad confirma existencia (BR-AUT-006).
 * Un servicio que no maneja existencias no tiene existencia que prometer: su precio lo fija la cotización.
 */
export function precioDeFicha(f: Ficha): number | null {
  const d: Disponibilidad | undefined = f.disponibilidad;
  return f.accion === 'vender' &&
    d?.estado === 'disponible' &&
    hayExistencia(d.existencia) &&
    typeof f.precio === 'number'
    ? f.precio
    : null;
}

const IMPORTE = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });

/** Un precio que dijo el servidor, en pesos. Solo se da formato: aquí no se suma ni se calcula nada. */
export const importe = (n: number): string => IMPORTE.format(n);

/** Dice con qué lista están los precios y si incluyen impuesto (DEC-130, punto 2). Vacío si el servidor no mandó la lista. */
export function textoDeLista(
  l: { nombre: string; moneda: string; impuestoIncluido: boolean } | undefined,
): string {
  return l
    ? `Precios de la lista «${l.nombre}» (${l.moneda}), ${l.impuestoIncluido ? 'con impuesto incluido' : 'sin impuesto incluido'}.`
    : '';
}

const OPCION: Readonly<Record<string, string>> = {
  original: 'original',
  equivalente: 'equivalente',
  generica: 'genérica',
};

/**
 * Por qué salió el renglón, en una frase corta, cuando no fue por el código ni por el texto (IT-054): quien vende ve que
 * «ALT-9981-X» encontró esa balata por su número alterno y no por un error. Solo repite lo que dijo el servidor.
 */
export function razonDeBusqueda(x: Resultado): string | undefined {
  if (x.sustituto) return `Reemplazada por ${x.sustituto.codigo}`;
  switch (x.coincidencia) {
    case 'codigoSecundario':
      return 'Por su código secundario';
    case 'numeroAlterno':
      return 'Por su número alterno';
    case 'parteReferencia':
      return `Por el número de parte (${OPCION[x.tipoOpcion] ?? x.tipoOpcion})`;
    case 'referenciaCruzada':
      return x.via
        ? x.via.relacion === 'equivalente'
          ? `Equivale al número buscado (su número: ${x.via.numero})`
          : x.via.relacion === 'sustituyeA'
            ? `Reemplaza al número buscado (su número: ${x.via.numero})`
            : `El número buscado la reemplaza (su número: ${x.via.numero})`
        : 'Por referencia cruzada';
    case 'sinonimo':
      return 'Por un sinónimo del texto';
    default:
      return undefined;
  }
}
