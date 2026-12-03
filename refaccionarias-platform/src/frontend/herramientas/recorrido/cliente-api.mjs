// Cliente mínimo de la API para sembrar y comprobar el recorrido (IT-049). Solo Node: `fetch`. Datos inventados.
import { randomUUID } from 'node:crypto';

export class ClienteApi {
  constructor(api, tokenTerminal) {
    this.api = api;
    this.tokenTerminal = tokenTerminal;
  }

  /** Llama a la API. Las mutaciones llevan su clave de idempotencia. Devuelve { estado, cuerpo }. */
  async llamar(metodo, ruta, { token, cuerpo, clave } = {}) {
    const cabeceras = { 'Content-Type': 'application/json', 'X-Dispositivo': this.tokenTerminal };
    if (token) cabeceras.Authorization = `Bearer ${token}`;
    if (metodo !== 'GET') cabeceras['Idempotency-Key'] = clave ?? randomUUID();
    const r = await fetch(this.api + ruta, {
      method: metodo,
      headers: cabeceras,
      body: cuerpo === undefined ? undefined : JSON.stringify(cuerpo),
    });
    const texto = await r.text();
    let json = null;
    try {
      json = texto ? JSON.parse(texto) : null;
    } catch {
      /* no era JSON */
    }
    return { estado: r.status, cuerpo: json, texto };
  }

  /** Igual que `llamar`, pero falla si la respuesta no es la esperada. Nunca imprime contraseñas: el texto del error las recorta. */
  async exigir(esperados, metodo, ruta, opciones) {
    const r = await this.llamar(metodo, ruta, opciones);
    if (!esperados.includes(r.estado))
      throw new Error(`${metodo} ${ruta} -> ${r.estado}: ${r.texto.slice(0, 400)}`);
    return r.cuerpo;
  }

  async iniciarSesion(nombreAcceso, contrasena) {
    const r = await this.llamar('POST', '/core/sesiones', { cuerpo: { nombreAcceso, contrasena } });
    if (r.estado !== 200)
      throw new Error(`Inicio de sesión de ${nombreAcceso}: ${r.estado} ${r.texto.slice(0, 300)}`);
    return {
      token: r.cuerpo.tokens.tokenAcceso,
      debeCambiar: r.cuerpo.debeCambiarContrasena,
      usuarioId: r.cuerpo.usuarioId,
    };
  }
}
