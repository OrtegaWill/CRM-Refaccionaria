import { signal } from '@angular/core';
import { EnvioCongelado, EnvioResuelto, ResultadoEnviable } from '@nucleo/comun/envio-congelado';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import {
  INTERVALO_DEL_LATIDO_MS,
  anotarOperacion,
  operacionesDeOtraPestana,
  operacionesSinResolver,
  renovarLatidoDeOperacion,
  resolverOperacion,
  tomarOperacion,
} from '@nucleo/compras';
import type { ComprasServicio, TipoDeOperacionDeCompras } from '@nucleo/compras';

export interface DatosDeOperacion {
  readonly tipo: TipoDeOperacionDeCompras;
  /** `compraId`, `recepcionId`, `correccionId` o `devolucionId`. */
  readonly operacionId: string;
  readonly compraId: string;
}

/**
 * `enviando` y `consultando` bloquean la pantalla; `por-confirmar` y `no-registrada` solo dejan repetir ese envío o consultarlo;
 * `otra-pestana` es que otra pestaña viva tiene una operación en curso de esa compra: aquí no se captura nada nuevo.
 */
export type FaseDeOperacion =
  'libre' | 'enviando' | 'por-confirmar' | 'consultando' | 'no-registrada' | 'otra-pestana';

/** Lo que el diario dejó sin resolver al recargar y qué dijo el servidor. */
export interface OperacionRecuperada {
  readonly tipo: TipoDeOperacionDeCompras;
  readonly operacionId: string;
  readonly existe: 'si' | 'no' | 'desconocido';
}

/** Códigos 409 que significan «eso ya estaba registrado»: un envío anterior sí llegó. Es un éxito, no un error. */
export const esYaRegistrada = (codigo: string | undefined): boolean =>
  /\.(?:[a-z_]+_)?ya_registrad[ao]$/.test(codigo ?? '');

/**
 * Una operación de COM que mueve inventario (recepción, corrección, devolución, compra con recepción inmediata), con su
 * respuesta posiblemente perdida (IT-038, criterio 2; L29). Envuelve el `EnvioCongelado` (misma clave y mismo cuerpo hasta
 * tener una respuesta definitiva) y anota en el diario local, **antes** de salir y en cada repetición, la clave y el
 * identificador de la operación. Mientras no se sabe si el servidor la aplicó, **no sale nada más**: solo ese mismo envío o
 * la consulta de si ya está registrado. Nunca se recalcula ni se edita.
 */
export class OperacionDeCompras<R extends ResultadoEnviable> {
  readonly fase = signal<FaseDeOperacion>('libre');

  private readonly envio = new EnvioCongelado<DatosDeOperacion, R>();
  private ultimo: DatosDeOperacion | null = null;
  private latido: ReturnType<typeof setInterval> | null = null;

  constructor(
    private readonly usuarioId: () => string | null,
    /** Pregunta al servidor si la operación quedó registrada: 200 sí, 404 no. */
    private readonly consultaDeRegistro: (
      tipo: TipoDeOperacionDeCompras,
      operacionId: string,
      compraId: string,
    ) => Promise<ResultadoApi<unknown>>,
  ) {}

  /** Hay un envío del que no se sabe si se aplicó (o que el servidor dijo no haber recibido y se puede repetir). */
  get hayEnvio(): boolean {
    return this.envio.porConfirmar();
  }

  /** Con algo sin resolver no se captura ni se envía nada distinto. */
  get ocupada(): boolean {
    return this.fase() !== 'libre';
  }

  /** La clave de idempotencia viaja en la llamada; el diario la anota antes de salir. Con algo por confirmar, no sale nada. */
  async enviar(
    datos: DatosDeOperacion,
    llamada: (clave: string) => Promise<R>,
  ): Promise<EnvioResuelto<DatosDeOperacion, R> | null> {
    if (this.ocupada) return null;
    // Otra pestaña viva tiene algo en curso de esta compra: no se envía nada hasta que termine (se recibiría dos veces).
    if (this.otraPestanaTieneAlgo(datos.compraId)) return null;
    this.ultimo = datos;
    this.fase.set('enviando');
    const resuelto = await this.envio.enviar(datos, (clave) => {
      this.anotar(datos, clave);
      this.iniciarLatido(datos.operacionId);
      return llamada(clave);
    });
    return this.cerrar(resuelto);
  }

  /** Repite exactamente el envío congelado: la misma llamada, el mismo cuerpo y la misma clave. */
  async reintentar(): Promise<EnvioResuelto<DatosDeOperacion, R> | null> {
    if (!this.envio.porConfirmar() || this.fase() === 'enviando' || this.fase() === 'consultando')
      return null;
    this.fase.set('enviando');
    return this.cerrar(await this.envio.reintentar());
  }

  /**
   * Pregunta si la operación quedó registrada. `si`: se descarta el envío y no se repite; `no`: se puede repetir el mismo
   * envío o cancelarlo; `desconocido`: todo queda como estaba.
   */
  async consultar(): Promise<'si' | 'no' | 'desconocido'> {
    if (this.fase() === 'otra-pestana') {
      // «Comprobar de nuevo»: si la otra pestaña ya terminó o murió, esta vuelve a quedar libre.
      if (this.compraAjena !== null) this.otraPestanaTieneAlgo(this.compraAjena);
      return 'desconocido';
    }
    const datos = this.ultimo;
    if (!datos || this.fase() === 'consultando') return 'desconocido';
    const antes = this.fase() === 'no-registrada' ? 'no-registrada' : 'por-confirmar';
    this.fase.set('consultando');
    const r = await this.consultaDeRegistro(datos.tipo, datos.operacionId, datos.compraId);
    if (r.ok) {
      this.terminar(datos);
      return 'si';
    }
    if (r.error.clase === 'no-existe') {
      this.fase.set('no-registrada');
      return 'no';
    }
    this.fase.set(antes);
    return 'desconocido';
  }

  /** Cancela un envío que el servidor confirmó que no registró: la captura vuelve a quedar disponible. */
  cancelarEnvio(): void {
    if (this.ultimo) this.terminar(this.ultimo);
  }

  /**
   * Después de recargar: lo que el diario dejó sin resolver de esta compra se consulta por su identificador; no se repite.
   * Una entrada que otra pestaña viva tiene en curso no se toca.
   */
  async recuperar(compraId: string): Promise<readonly OperacionRecuperada[]> {
    const usuario = this.usuarioId();
    if (usuario === null) return [];
    this.otraPestanaTieneAlgo(compraId);
    const recuperadas: OperacionRecuperada[] = [];
    for (const e of operacionesSinResolver(usuario, compraId)) {
      if (!tomarOperacion(e.operacionId)) continue;
      const r = await this.consultaDeRegistro(e.tipo, e.operacionId, e.compraId);
      const existe = r.ok ? 'si' : r.error.clase === 'no-existe' ? 'no' : 'desconocido';
      if (existe !== 'desconocido') resolverOperacion(e.operacionId);
      recuperadas.push({ tipo: e.tipo, operacionId: e.operacionId, existe });
    }
    return recuperadas;
  }

  private compraAjena: string | null = null;

  /** ¿Otra pestaña viva de esta persona tiene algo en curso de esa compra? Deja la fase al día en un sentido y en el otro. */
  private otraPestanaTieneAlgo(compraId: string): boolean {
    const usuario = this.usuarioId();
    if (usuario === null) return false;
    const hay = operacionesDeOtraPestana(usuario, compraId).length > 0;
    if (hay && this.fase() === 'libre') {
      this.compraAjena = compraId;
      this.fase.set('otra-pestana');
    } else if (!hay && this.fase() === 'otra-pestana') {
      this.compraAjena = null;
      this.fase.set('libre');
    }
    return hay;
  }

  /** La sesión terminó o la pantalla se limpió: el envío no pasa a otra persona. */
  descartar(): void {
    this.detenerLatido();
    this.envio.descartar();
    this.ultimo = null;
    this.fase.set('libre');
  }

  private cerrar(
    r: EnvioResuelto<DatosDeOperacion, R> | null,
  ): EnvioResuelto<DatosDeOperacion, R> | null {
    if (!r) {
      this.fase.set('libre');
      return null;
    }
    if (r.destino === 'por-confirmar') {
      this.fase.set('por-confirmar');
      return r;
    }
    this.terminar(r.datos);
    return r;
  }

  private terminar(d: DatosDeOperacion): void {
    this.detenerLatido();
    resolverOperacion(d.operacionId);
    this.envio.descartar();
    this.fase.set('libre');
  }

  private anotar(d: DatosDeOperacion, clave: string): void {
    const usuario = this.usuarioId();
    if (usuario === null) return;
    anotarOperacion({
      usuarioId: usuario,
      tipo: d.tipo,
      clave,
      operacionId: d.operacionId,
      compraId: d.compraId,
    });
  }

  private iniciarLatido(operacionId: string): void {
    this.detenerLatido();
    this.latido = setInterval(() => renovarLatidoDeOperacion(operacionId), INTERVALO_DEL_LATIDO_MS);
  }

  private detenerLatido(): void {
    if (this.latido !== null) clearInterval(this.latido);
    this.latido = null;
  }
}

/**
 * La consulta de «¿quedó registrada?» de cada tipo (SPEC-COM-001, «Si se pierde la respuesta»): 200 es que sí, 404 que no. Una
 * corrección se busca entre las `correcciones` de las recepciones de su compra, y si no está se dice 404.
 */
export function consultaDeRegistroDe(
  api: ComprasServicio,
): (
  tipo: TipoDeOperacionDeCompras,
  operacionId: string,
  compraId: string,
) => Promise<ResultadoApi<unknown>> {
  return async (tipo, operacionId, compraId) => {
    switch (tipo) {
      case 'compra':
        return api.obtenerCompra(operacionId);
      case 'recepcion':
        return api.obtenerRecepcion(operacionId);
      case 'devolucion':
        return api.obtenerDevolucion(operacionId);
      case 'correccion': {
        const r = await api.listarRecepciones(compraId);
        if (!r.ok) return r;
        return r.valor.datos.some((x) => x.correcciones?.some((c) => c.id === operacionId))
          ? r
          : { ok: false, error: { clase: 'no-existe', mensaje: '', recargar: false } };
      }
    }
  };
}
