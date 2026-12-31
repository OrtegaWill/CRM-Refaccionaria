// IT-1075, retoque: leer el cuerpo de una respuesta aunque el navegador ya lo haya soltado.

/**
 * El cuerpo JSON de una respuesta. Si el navegador ya lo soltó (Chromium: «No data found for resource», visto en la corrida
 * 52310923076 con `/syn/equipo`), se vuelve a pedir la misma dirección desde la página: es una consulta, con la misma conexión y
 * el mismo certificado de cliente. Si la segunda lectura también falla, el error sube tal cual.
 */
export async function cuerpoDe(p, respuesta) {
  try {
    return await respuesta.json();
  } catch {
    return p.evaluate(
      (u) => fetch(u, { credentials: 'include' }).then((r) => r.json()),
      respuesta.url(),
    );
  }
}
