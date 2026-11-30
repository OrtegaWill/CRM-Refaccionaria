// Palabras del giro que la biblioteca ui no puede mencionar (regla dura 2, NFR-MAN-02).
// Misma lista que PalabrasProhibidas de
// src/backend/Pruebas/Arquitectura/Reglas/ReglasArquitectura.cs: si cambia allá, se cambia aquí.
// Se comparan palabras completas, sin acentos y sin importar mayúsculas.
export const PALABRAS_PROHIBIDAS = new Set([
  'venta',
  'ventas',
  'producto',
  'productos',
  'parte',
  'partes',
  'autoparte',
  'autopartes',
  'refaccion',
  'refacciones',
  'refaccionaria',
  'refaccionarias',
  'oem',
  'aftermarket',
  'llanta',
  'llantas',
  'balata',
  'balatas',
  'amortiguador',
  'amortiguadores',
  'carroceria',
  'chasis',
  'kilometraje',
  'odometro',
  'vehiculo',
  'vehiculos',
  'vehicular',
  'vehiculares',
  'automovil',
  'automoviles',
  'automotriz',
  'automotrices',
  'automotor',
  'automotores',
  'camioneta',
  'camionetas',
  'vin',
  'placa',
  'placas',
  'taller',
  'talleres',
  'mecanico',
  'mecanicos',
  'mecanica',
  'cfdi',
  'sat',
  'rfc',
  'pac',
  'timbre',
  'timbres',
  'timbrado',
  'timbrar',
  'timbrada',
  'timbrados',
  'factura',
  'facturas',
  'facturar',
  'facturado',
  'facturada',
  'facturados',
  'facturadas',
  'facturando',
  'facturan',
  'facture',
  'facturacion',
  'facturaciones',
  'autofactura',
  'autofacturas',
  'autofacturacion',
]);

const CON_ACENTO = 'áéíóúüñÁÉÍÓÚÜÑ';
const SIN_ACENTO = 'aeiouunAEIOUUN';

/** Palabras prohibidas que aparecen en el texto (identificadores, comentarios, cadenas). */
export function buscarGiro(texto) {
  let limpio = '';
  for (const c of texto) {
    const i = CON_ACENTO.indexOf(c);
    limpio += i >= 0 ? SIN_ACENTO[i] : c;
  }
  const encontradas = new Set();
  // Parte el texto en palabras, separando también camelCase y PascalCase.
  for (const m of limpio.matchAll(/[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+/g)) {
    const p = m[0].toLowerCase();
    if (PALABRAS_PROHIBIDAS.has(p)) encontradas.add(p);
  }
  return [...encontradas];
}
