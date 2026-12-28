// Banderas que el recorrido enciende en SU copia de la aplicación (el producto las enciende el coordinador).
// F1 de la prueba a fondo: el recorrido `rediseno` también recorre Taller, así que necesita `taller` encendida; sin ella
// el enlace «Taller» no existe en el riel y el guion revienta y deja sin datos el celular.
export function banderasDelRecorrido(recorrer) {
  return {
    // IT-1035: `rediseno` recorre también las tres pantallas de Fiscal en Administración; como Taller, su copia enciende `fis`.
    fis: recorrer[0] === 'facturacion' || recorrer.includes('rediseno'),
    anticipos: recorrer[0] === 'anticipos',
    taller: recorrer[0] === 'taller' || recorrer.includes('rediseno'),
    // IT-1072: Administración > PCs solo existe con `pcConParDeClaves`; con ella el navegador se activa como PC antes de entrar,
    // así que solo la enciende `pcs`, que se pide solo. IT-1075: también `equipo` (las pantallas de entrada de la PC), solo también.
    // IT-1128: `movil` también (sin ella no existe `/autorizar-equipo`); se pide solo y compila aparte la copia con ella apagada.
    pcConParDeClaves: recorrer[0] === 'pcs' || recorrer[0] === 'equipo' || recorrer[0] === 'movil',
  };
}
