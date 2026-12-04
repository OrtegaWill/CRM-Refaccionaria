import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  signal,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { uuidV7 } from '@nucleo/comun/identificadores';
import {
  AVISO_SIN_DIARIO,
  AVISO_SIN_PESTANA_AL_COMPROBAR,
  OperacionConDiario,
} from '@nucleo/comun/operacion-con-diario';
import {
  INTERVALO_DEL_LATIDO_MS,
  MENSAJES_INV,
  diarioDeSolicitudes,
  guardarPorReutilizar,
  porReutilizar,
  soltarPorReutilizar,
} from '@nucleo/inventarios';
import type { ErrorDeApi, ResultadoApi, TipoDeSolicitud } from '@nucleo/inventarios';
import { Aviso, Boton, NotificacionServicio, RefSuperposicion, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PREGUNTA_DE_DESCARTE } from './captura-sesion';

/** Texto de la pregunta al cerrar una solicitud de la que no se sabe si quedó registrada. */
const PREGUNTA_SIN_RESPUESTA = {
  titulo: 'Solicitud sin respuesta',
  mensaje:
    'La solicitud puede haber quedado registrada. Si cierras, al abrir otra solicitud se comprueba si quedó; antes de capturarla otra vez, revisa la lista. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

interface DatosDelEnvio {
  readonly tipo: TipoDeSolicitud;
  readonly solicitudId: string;
}

/**
 * Una solicitud de ajuste o de traspaso que no se duplica aunque se pierda la respuesta (IT-174, H2; SPEC-INV-002 §5.1;
 * L27). La terminal genera el identificador del documento y lo conserva en los reintentos; el envío queda congelado (mismo
 * cuerpo y misma clave) y anotado en el diario (solo identificadores). Sin respuesta, o al abrir el panel tras cerrarlo o
 * recargar, se pregunta con `GET /{id}` si quedó registrada. Un 404 deja repetir con **el mismo** identificador (si el
 * original llega tarde, o si es de alguien que quien solo solicita no ve, el servidor responde `ya_registrado` y no se
 * duplica). Debe crearse en el constructor del panel.
 */
export class SolicitudSinRespuesta<T extends { readonly folio: string }> {
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private identificador: string;
  /** Cambia al limpiar o destruir: lo que responda después ya no se aplica a la pantalla. */
  private vuelta = 0;
  private ultimaConsulta: ResultadoApi<T> | null = null;

  readonly error = signal<ErrorDeApi | null>(null);
  readonly aviso = signal<string | null>(null);
  readonly anteriorNoRegistrado = signal(false);
  readonly recuperando = signal(true);

  readonly op: OperacionConDiario<DatosDelEnvio, ResultadoApi<T>>;
  /** Hay una anterior de la que el servidor no pudo decir nada: no sale otra hasta saberlo. */
  readonly dudosa = computed(() => this.op.recuperadas().some((r) => r.existe === 'desconocido'));
  /** Mientras algo está en el aire, o sin saber, no sale otra solicitud. */
  readonly bloqueada = computed(
    () =>
      this.recuperando() ||
      this.op.fase() !== 'libre' ||
      this.dudosa() ||
      this.anteriorNoRegistrado(),
  );

  constructor(
    private readonly tipo: TipoDeSolicitud,
    obtener: (id: string) => Promise<ResultadoApi<T>>,
    private readonly ref: RefSuperposicion<T | false>,
  ) {
    this.identificador = this.siguienteIdentificador();
    this.op = new OperacionConDiario<DatosDelEnvio, ResultadoApi<T>>({
      usuarioId: () => this.sesion.usuario(),
      consulta: async (d) => {
        const usuario = this.sesion.usuario();
        const r = await obtener(d.solicitudId);
        // Aquí, antes de que el diario resuelva la entrada y aunque el panel ya se haya cerrado: el 404 guarda el
        // identificador para reutilizarlo; si quedó registrado, se suelta.
        if (usuario !== null && r.ok) soltarPorReutilizar(usuario, tipo, d.solicitudId);
        else if (usuario !== null && !r.ok && r.error.clase === 'no-existe')
          guardarPorReutilizar(usuario, tipo, d.solicitudId);
        return (this.ultimaConsulta = r);
      },
      // Al descartar con el envío en el aire no quedan datos: la entrada del diario se conserva y se consulta después.
      idDe: (d) => d?.solicitudId ?? '',
      grupoDe: (d) => d.tipo,
      anotar: (usuarioId, d, clave) => diarioDeSolicitudes.anotar({ usuarioId, clave, ...d }),
      exigeDiario: () => true,
      renovarLatido: (id) => diarioDeSolicitudes.renovarLatido(id),
      sinResolver: (u) => this.entradas(diarioDeSolicitudes.sinResolver(u)),
      deOtraPestana: (u) => this.entradas(diarioDeSolicitudes.deOtraPestana(u)),
      tomar: (id, ahora, abandonada) => diarioDeSolicitudes.tomar(id, ahora, abandonada),
      resolver: (id) => diarioDeSolicitudes.resolver(id),
      intervaloDelLatidoMs: INTERVALO_DEL_LATIDO_MS,
    });
    inject(DestroyRef).onDestroy(() => this.limpiar());
    void this.iniciar();
  }

  /** El `ajusteId` o `traspasoId` con el que sale la solicitud: si hay uno por reutilizar (de otra pestaña), ese. */
  get id(): string {
    const usuario = this.sesion.usuario();
    if (usuario === null) return this.identificador;
    return porReutilizar(usuario, this.tipo, this.identificador) ?? this.identificador;
  }

  /** Se está enviando o consultando: el panel no se cierra. */
  get enCurso(): boolean {
    return this.op.fase() === 'enviando' || this.op.fase() === 'consultando';
  }

  async enviar(llamada: (clave: string) => Promise<ResultadoApi<T>>): Promise<void> {
    if (this.bloqueada()) return;
    this.error.set(null);
    this.aviso.set(null);
    const usuario = this.sesion.usuario();
    // Algo anotado sin comprobar (por ejemplo, tras volver a entrar): primero se comprueba.
    if (usuario !== null && this.pendientes(usuario).length > 0) return this.iniciar();
    if (!diarioDeSolicitudes.disponible()) {
      this.error.set({ clase: 'regla', mensaje: AVISO_SIN_DIARIO, recargar: false });
      return;
    }
    const vuelta = this.vuelta;
    this.identificador = this.id;
    const datos = { tipo: this.tipo, solicitudId: this.identificador };
    this.resolver(vuelta, await this.op.enviar(datos, llamada));
  }

  /** Repite exactamente la solicitud congelada: mismo identificador, mismo cuerpo y misma clave. */
  async reintentar(): Promise<void> {
    this.error.set(null);
    const vuelta = this.vuelta;
    this.resolver(vuelta, await this.op.reintentar());
  }

  async consultar(): Promise<void> {
    this.error.set(null);
    const vuelta = this.vuelta;
    this.ultimaConsulta = null;
    const otraPestana = this.op.fase() === 'otra-pestana';
    const r = await this.op.consultar();
    if (vuelta !== this.vuelta) return;
    // «Comprobar de nuevo»: si la otra pestaña ya murió, se recuperó lo que dejó.
    if (otraPestana) return this.avisarRecuperadas();
    // El tipo del campo se estrecharía a `null`: lo escribe la consulta.
    const c = this.ultimaConsulta as ResultadoApi<T> | null;
    if (r === 'si' && c?.ok) {
      this.notificaciones.mostrar(
        `La solicitud sí quedó registrada con el folio ${c.valor.folio}.`,
      );
      this.ref.cerrar(false);
    } else if (r === 'desconocido' && c && !c.ok) this.error.set(c.error);
  }

  /** El servidor dijo no tenerla: se vuelve a la captura para corregirla, con el mismo identificador. */
  corregir(): void {
    this.op.cancelarEnvio();
  }

  async consultarAnteriores(): Promise<void> {
    const vuelta = this.vuelta;
    await this.op.consultarRecuperadas();
    if (vuelta === this.vuelta) this.avisarRecuperadas();
  }

  /** La sesión terminó o el panel se destruyó: nada pasa a otra persona; lo anotado se queda en el diario. */
  limpiar(): void {
    this.vuelta++;
    this.op.descartar();
    this.op.recuperadas.set([]);
    this.identificador = this.siguienteIdentificador();
    this.error.set(null);
    this.aviso.set(null);
    this.anteriorNoRegistrado.set(false);
    this.recuperando.set(false);
  }

  /** Cierre del panel: mientras se envía no se cierra; sin respuesta, avisa que pudo registrarse. */
  guardarCierre(hayCaptura: () => boolean): void {
    this.ref.guardia = () => {
      if (this.enCurso) return false;
      if (this.op.fase() === 'por-confirmar')
        return confirmar(this.superposicion, PREGUNTA_SIN_RESPUESTA);
      return hayCaptura() ? confirmar(this.superposicion, PREGUNTA_DE_DESCARTE) : true;
    };
  }

  private async iniciar(): Promise<void> {
    const vuelta = this.vuelta;
    this.recuperando.set(true);
    await this.op.recuperar(this.tipo);
    if (vuelta !== this.vuelta) return;
    this.avisarRecuperadas();
    this.recuperando.set(false);
  }

  private avisarRecuperadas(): void {
    const recuperadas = this.op.recuperadas();
    const no = recuperadas.find((r) => r.existe === 'no');
    if (no) {
      // Se conserva su identificador: si el original llega tarde, lo que se capture ahora no lo duplica.
      this.identificador = no.solicitudId;
      this.anteriorNoRegistrado.set(true);
    }
    if (recuperadas.some((r) => r.existe === 'si' && r.solicitudId === this.identificador))
      this.identificador = this.siguienteIdentificador();
    if (recuperadas.some((r) => r.existe === 'si'))
      this.aviso.set(
        'Una solicitud anterior sin respuesta sí quedó registrada: revisa la lista antes de capturar otra.',
      );
  }

  private resolver(
    vuelta: number,
    e: Awaited<ReturnType<OperacionConDiario<DatosDelEnvio, ResultadoApi<T>>['enviar']>>,
  ): void {
    // Salió antes de limpiar: la operación no vuelve a quedar a la vista (su anotación sigue en el diario).
    if (vuelta !== this.vuelta) return this.op.descartar();
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.soltar();
      const nombre = this.tipo === 'ajuste' ? 'Ajuste' : 'Traspaso';
      this.notificaciones.mostrar(`${nombre} ${r.valor.folio} solicitado`);
      this.ref.cerrar(r.valor);
      return;
    }
    const yaRegistrado = `inv.${this.tipo}.ya_registrado`;
    if (r.error.codigo === yaRegistrado) {
      this.soltar();
      this.notificaciones.mostrar(MENSAJES_INV[yaRegistrado]);
      this.ref.cerrar(false);
      return;
    }
    // El identificador no sirve (tomado en otra empresa o sucursal): el siguiente envío lleva otro.
    if (rechazaElCampo(r.error, `${this.tipo}Id`)) {
      this.soltar();
      this.identificador = this.siguienteIdentificador();
    }
    this.error.set(r.error);
  }

  /** El que esta persona tenga por reutilizar para este tipo o, si no hay, uno nuevo. */
  private siguienteIdentificador(): string {
    const usuario = this.sesion.usuario();
    return (usuario === null ? null : porReutilizar(usuario, this.tipo)) ?? uuidV7();
  }

  private soltar(): void {
    const usuario = this.sesion.usuario();
    if (usuario !== null) soltarPorReutilizar(usuario, this.tipo, this.identificador);
  }

  private pendientes(usuario: string) {
    return diarioDeSolicitudes.sinResolver(usuario, undefined, (e) => e.tipo === this.tipo);
  }

  private entradas(lista: ReturnType<typeof diarioDeSolicitudes.sinResolver>) {
    return lista
      .filter((e) => e.tipo === this.tipo)
      .map((e) => ({
        id: e.solicitudId,
        dueno: e.dueno,
        datos: { tipo: e.tipo, solicitudId: e.solicitudId },
      }));
  }
}

function rechazaElCampo(e: ErrorDeApi, campo: string): boolean {
  const detalle = e.cuerpo?.['detalle'];
  return Array.isArray(detalle) && detalle.some((d) => d?.campo === campo);
}

/** Lo que se dice y se ofrece mientras no se sabe si una solicitud quedó registrada. */
@Component({
  selector: 'app-avisos-de-solicitud',
  imports: [Aviso, Boton],
  template: `
    @let s = solicitud();
    @if (s.error(); as e) {
      <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
    }
    @if (s.aviso(); as a) {
      <ui-aviso tono="correcto" data-ya-registrado>{{ a }}</ui-aviso>
    }
    @if (s.op.sinPestana()) {
      <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
    }
    @switch (s.op.fase()) {
      @case ('por-confirmar') {
        <ui-aviso tono="advertencia" titulo="No sabemos si quedó registrada" data-por-confirmar>
          No se recibió respuesta. No la captures otra vez.
          <button
            uiBoton
            type="button"
            variante="primario"
            data-reintentar
            (click)="s.reintentar()"
          >
            Reintentar con los mismos datos
          </button>
          <button uiBoton type="button" data-consultar (click)="s.consultar()">
            Consultar si ya se registró
          </button>
        </ui-aviso>
      }
      @case ('consultando') {
        <ui-aviso tono="informacion" data-consultando>Consultando si quedó registrada.</ui-aviso>
      }
      @case ('no-registrada') {
        <ui-aviso tono="advertencia" titulo="La solicitud no quedó registrada" data-no-registrada>
          <button uiBoton type="button" data-repetir (click)="s.reintentar()">Repetirla</button>
          <button uiBoton type="button" data-corregir (click)="s.corregir()">
            Corregir la captura
          </button>
        </ui-aviso>
      }
      @case ('otra-pestana') {
        <ui-aviso tono="informacion" data-otra-pestana>
          Otra pestaña está enviando una solicitud como esta.
          <button uiBoton type="button" data-comprobar (click)="s.consultar()">
            Comprobar de nuevo
          </button>
        </ui-aviso>
      }
    }
    @if (s.anteriorNoRegistrado()) {
      <ui-aviso tono="advertencia" data-anterior-no-registrado>
        Una solicitud anterior sin respuesta no quedó registrada. Si todavía hace falta, captúrala
        de nuevo.
        <button
          uiBoton
          type="button"
          data-confirmar-nueva
          (click)="s.anteriorNoRegistrado.set(false)"
        >
          Entendido, capturar
        </button>
      </ui-aviso>
    }
    @if (s.dudosa()) {
      <ui-aviso tono="advertencia" data-dudosa>
        No se pudo comprobar una solicitud anterior. No se envía otra hasta saberlo.
        <button uiBoton type="button" data-consultar-anterior (click)="s.consultarAnteriores()">
          Consultar si ya se registró
        </button>
      </ui-aviso>
    }
  `,
  styles: ':host { display: contents; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AvisosDeSolicitud<T extends { readonly folio: string }> {
  readonly solicitud = input.required<SolicitudSinRespuesta<T>>();
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
}
