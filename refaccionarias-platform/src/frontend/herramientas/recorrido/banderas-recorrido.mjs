// Banderas que el recorrido enciende en SU copia de la aplicación (el producto las enciende el coordinador).
// `taller` ya no se decide aquí: el producto la trae encendida (IT-1123, DEC-336).

/**
 * IT-1406 e IT-1407: capítulos del recorrido `manual` cuyo guion activa el navegador como PC antes de entrar. Con `--capitulo` igual a
 * EXACTAMENTE uno de ellos, la copia lleva `pcConParDeClaves`; con cualquier otra lista (o sin `--capitulo`) sigue apagada,
 * porque los guiones de los demás capítulos entran sin activar la PC.
 */
export const CAPITULOS_CON_PC = Object.freeze(['administracion', 'primeros-pasos']);

/**
 * Los capítulos de `--capitulo a,b` como los lee `capitulosPedidos` de `manual.mjs` (sin repetidos, sin espacios); `null` sin la
 * opción o sin valor (en ese caso `manual.mjs` corre todos o falla).
 */
export function capitulosDelArgumento(argv = []) {
  const i = argv.indexOf('--capitulo');
  if (i === -1) return null;
  const valor = argv[i + 1];
  if (!valor || valor.startsWith('--')) return null;
  return [...new Set(valor.split(',').map((x) => x.trim()))];
}

/** Si el recorrido `manual` con estos argumentos pide un solo capítulo y es de los que activan la PC (IT-1406). */
export function manualConPc(argv = []) {
  const capitulos = capitulosDelArgumento(argv);
  return capitulos?.length === 1 && CAPITULOS_CON_PC.includes(capitulos[0]);
}

/**
 * `recorrer`: los recorridos pedidos (`recorrido.mjs` los pide solos o en la lista de `TODOS`). `argv`: los argumentos de la
 * corrida; por omisión, los del proceso, que son los que lee `recorrido.mjs` (así su llamada no cambia).
 */
export function banderasDelRecorrido(recorrer, argv = process.argv.slice(2)) {
  return {
    fis: recorrer[0] === 'facturacion',
    anticipos: recorrer[0] === 'anticipos',
    // IT-1072: Administración > PCs solo existe con `pcConParDeClaves`; con ella el navegador se activa como PC antes de entrar,
    // así que solo la enciende `pcs`, que se pide solo. IT-1075: también `equipo` (las pantallas de entrada de la PC), solo también.
    // IT-1128: `movil` también (sin ella no existe `/autorizar-equipo`); se pide solo y compila aparte la copia con ella apagada.
    // IT-1406: y `manual` con `--capitulo administracion` (solo ese), cuyo guion también activa antes la PC. IT-1407: o con
    // `--capitulo primeros-pasos` (solo ese), que activa una PC de almacén para la captura 08.
    pcConParDeClaves:
      recorrer[0] === 'pcs' ||
      recorrer[0] === 'equipo' ||
      recorrer[0] === 'movil' ||
      (recorrer[0] === 'manual' && manualConPc(argv)),
  };
}
