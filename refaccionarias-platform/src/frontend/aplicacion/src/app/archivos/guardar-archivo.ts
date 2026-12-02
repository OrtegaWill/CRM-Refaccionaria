/**
 * Entrega un archivo al navegador como descarga (IT-029, C5). Crea un enlace temporal, lo pulsa y lo suelta: no deja
 * nada en el documento ni en el almacenamiento. `URL.createObjectURL` puede faltar (pruebas): entonces no hace nada.
 */
export function guardarArchivo(contenido: Blob, nombre: string, documento: Document): void {
  if (typeof URL === 'undefined' || typeof URL.createObjectURL !== 'function') return;
  const url = URL.createObjectURL(contenido);
  const enlace = documento.createElement('a');
  enlace.href = url;
  enlace.download = nombre;
  enlace.hidden = true;
  documento.body.appendChild(enlace);
  enlace.click();
  enlace.remove();
  URL.revokeObjectURL(url);
}
