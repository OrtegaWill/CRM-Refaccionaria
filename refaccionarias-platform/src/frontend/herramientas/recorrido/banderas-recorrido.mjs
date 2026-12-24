// Banderas que el recorrido enciende en SU copia de la aplicación (el producto las enciende el coordinador).
// F1 de la prueba a fondo: el recorrido `rediseno` también recorre Taller, así que necesita `taller` encendida; sin ella
// el enlace «Taller» no existe en el riel y el guion revienta y deja sin datos el celular.
export function banderasDelRecorrido(recorrer) {
  return {
    fis: recorrer[0] === 'facturacion',
    anticipos: recorrer[0] === 'anticipos',
    taller: recorrer[0] === 'taller' || recorrer.includes('rediseno'),
  };
}
