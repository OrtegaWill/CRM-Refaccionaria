import type { ApplicationConfig } from '@angular/core';
import { Banderas, ENTORNO, Entorno } from '@nucleo/configuracion/entorno';

/**
 * Banderas de la instalación (IT-589; DEC-269, DEC-270): al arrancar se lee `banderas.json`, servido
 * junto a `index.html`, con la forma `{"banderas":{"taller":true}}`. Solo lo escribe el instalador
 * en la demostración. Sin archivo, o si es inválido, valen las banderas compiladas. Los permisos los
 * sigue aplicando el servidor.
 */

/**
 * Lo único que el archivo puede encender o apagar: pantallas. Las banderas de identidad de la PC,
 * contraseñas y autorizaciones quedan como se compilaron.
 */
const DE_PANTALLA: readonly (keyof Banderas)[] = [
  'terCat',
  'inv',
  'aut',
  'venPos',
  'cotizaciones',
  'devoluciones',
  'com',
  'fin',
  'crm',
  'rep',
  'fis',
  'anticipos',
  'taller',
];

/** Un servidor que no responde no detiene el arranque más de este tiempo. */
const ESPERA_MS = 3000;

const esObjeto = (v: unknown): v is Record<string, unknown> =>
  typeof v === 'object' && v !== null && !Array.isArray(v);

/** El entorno compilado con las banderas del archivo; un archivo inválido no cambia nada. */
export function conBanderas(compilado: Entorno, contenido: unknown): Entorno {
  const pedidas = esObjeto(contenido) ? contenido['banderas'] : undefined;
  if (!esObjeto(pedidas)) return compilado;
  const cambios: Partial<Record<keyof Banderas, boolean>> = {};
  for (const bandera of DE_PANTALLA) {
    if (!Object.hasOwn(pedidas, bandera)) continue;
    const valor = pedidas[bandera];
    if (typeof valor !== 'boolean') return compilado;
    cambios[bandera] = valor;
  }
  return { ...compilado, banderas: { ...compilado.banderas, ...cambios } };
}

export async function cargarEntorno(
  compilado: Entorno,
  pedir: typeof fetch = (entrada, opciones) => fetch(entrada, opciones),
): Promise<Entorno> {
  try {
    const respuesta = await pedir(new URL('banderas.json', document.baseURI), {
      cache: 'no-store',
      signal: AbortSignal.timeout(ESPERA_MS),
    });
    return respuesta.ok ? conBanderas(compilado, await respuesta.json()) : compilado;
  } catch {
    // Sin archivo el servidor responde index.html (no es JSON): se cae aquí.
    return compilado;
  }
}

/** La configuración de la aplicación con el entorno efectivo (el último proveedor gana). */
export async function configuracionDeArranque(
  config: ApplicationConfig,
  compilado: Entorno,
  pedir?: typeof fetch,
): Promise<ApplicationConfig> {
  const efectivo = await cargarEntorno(compilado, pedir);
  return { ...config, providers: [...config.providers, { provide: ENTORNO, useValue: efectivo }] };
}
