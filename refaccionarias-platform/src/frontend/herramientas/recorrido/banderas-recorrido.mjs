// Banderas que el recorrido enciende en SU copia de la aplicación (el producto las enciende el coordinador).
// `taller` ya no se decide aquí: el producto la trae encendida (IT-1123, DEC-336).

/** Las banderas con que se compiló la copia de esta corrida; `null` si no se compiló (copia reutilizada con `--reusar-web`). */
let deLaCopia = null;

export function banderasDelRecorrido(recorrer) {
  deLaCopia = {
    // IT-1035: `rediseno` recorre también las tres pantallas de Fiscal en Administración, pero solo cuando se pide SOLO: en una
    // corrida encadenada (`todos`) la copia es una sola y `menus` y `detalles-rediseno` esperan `fis` apagada.
    fis: recorrer[0] === 'facturacion' || (recorrer.length === 1 && recorrer[0] === 'rediseno'),
    anticipos: recorrer[0] === 'anticipos',
    // IT-1072: Administración > PCs solo existe con `pcConParDeClaves`; con ella el navegador se activa como PC antes de entrar,
    // así que solo la enciende `pcs`, que se pide solo. IT-1075: también `equipo` (las pantallas de entrada de la PC), solo también.
    // IT-1128: `movil` también (sin ella no existe `/autorizar-equipo`); se pide solo y compila aparte la copia con ella apagada.
    pcConParDeClaves: recorrer[0] === 'pcs' || recorrer[0] === 'equipo' || recorrer[0] === 'movil',
  };
  return { ...deLaCopia };
}

/** IT-1035: lo que `banderasDelRecorrido` dio para la copia de esta corrida (mismo proceso), para que un recorrido sepa qué esperar. */
export const banderasDeLaCopia = () => (deLaCopia ? { ...deLaCopia } : null);
