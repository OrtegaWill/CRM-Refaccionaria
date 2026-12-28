import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  afterRenderEffect,
  Injector,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { tap } from 'rxjs';
import { llamarApi } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import {
  MENSAJES_SYN,
  MENSAJE_EQUIPO_ANDROID_OTRO_NAVEGADOR,
  MENSAJE_EQUIPO_CODIGO_NO_VALIDO,
  MENSAJE_EQUIPO_DEMASIADOS_INTENTOS,
  MENSAJE_EQUIPO_EN_PC,
  MENSAJE_EQUIPO_FALTA_CODIGO,
  MENSAJE_EQUIPO_INSTALAR,
  MENSAJE_EQUIPO_IPHONE_OTRO_NAVEGADOR,
  MENSAJE_EQUIPO_UNA_SOLA_VEZ,
} from '@nucleo/dispositivo/syn.mensajes';
import { MENSAJE_SERVIDOR } from '@nucleo/sesion/mensajes';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { detectarEquipo } from './detectar-equipo';

/** Respuesta 201 de `POST /syn/activacion/movil` (contrato de IT-854). */
interface RespuestaActivacionDeMovil {
  readonly dispositivoId: string;
  readonly contrasena: string;
  readonly descarga: string;
}

/** Lo único que se enseña una vez. Vive en una señal de esta pantalla y en ningún otro lado. */
interface Entrega {
  readonly contrasena: string;
  readonly descarga: string;
}

/**
 * «Autorizar equipo» de teléfonos y tabletas (IT-855; enmienda de SPEC-SYN-001 §6.5, DEC-314). Con el código de 8
 * dígitos pide al servidor el certificado del equipo, muestra su contraseña una sola vez y ofrece la única descarga.
 * La contraseña no se guarda en ningún almacenamiento ni en ningún servicio: al cerrar o al salir de la pantalla se
 * vacía. `descarga` se abre navegando, nunca con `fetch` (cualquier GET gasta la descarga). En una PC solo explica el
 * guion; en iPhone fuera de Safari y en Android fuera de
 * Chrome no pide el código, para no gastarlo.
 */
@Component({
  selector: 'app-autorizar-equipo',
  imports: [Aviso, Boton, Campo],
  templateUrl: './autorizar-equipo.html',
  styleUrl: './autorizar-equipo.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AutorizarEquipo {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);
  private readonly injector = inject(Injector);

  protected readonly equipo = detectarEquipo(globalThis.navigator);
  protected readonly textoPc = MENSAJE_EQUIPO_EN_PC;
  protected readonly textoSafari = MENSAJE_EQUIPO_IPHONE_OTRO_NAVEGADOR;
  protected readonly textoChrome = MENSAJE_EQUIPO_ANDROID_OTRO_NAVEGADOR;
  protected readonly textoUnaVez = MENSAJE_EQUIPO_UNA_SOLA_VEZ;
  protected readonly textoInstalar = MENSAJE_EQUIPO_INSTALAR;

  /** La dirección de esta pantalla, para abrirla en el otro navegador. */
  protected readonly direccion = new URL('autorizar-equipo', document.baseURI).href;
  protected readonly avisoCopia = signal<string | null>(null);
  protected readonly codigo = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly entrega = signal<Entrega | null>(null);
  protected readonly descargado = signal(false);
  protected readonly terminado = signal(false);
  private readonly titulo = viewChild.required<ElementRef<HTMLElement>>('titulo');

  private readonly campoCodigo = viewChild('campoCodigo', { read: ElementRef<HTMLElement> });

  constructor() {
    // `ui-campo` todavía no tiene entrada de autocompletado (llega con IT-973): se pone en su `input`.
    afterRenderEffect(() => {
      const campo = this.campoCodigo()?.nativeElement as HTMLElement | undefined;
      campo?.querySelector('input')?.setAttribute('autocomplete', 'one-time-code');
    });
    inject(DestroyRef).onDestroy(() => this.entrega.set(null));
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    const equipo = this.equipo;
    if (this.enviando() || equipo.tipo !== 'movil' || equipo.otroNavegador) return;
    this.error.set(null);
    this.terminado.set(false);
    const codigo = this.codigo().replace(/\s+/g, '');
    this.errorCodigo.set(/^\d{8}$/.test(codigo) ? null : MENSAJE_EQUIPO_FALTA_CODIGO);
    if (this.errorCodigo()) return;

    this.enviando.set(true);
    const ruta = `${this.entorno.urlApi}/syn/activacion/movil`;
    let estado = 0;
    const r = await llamarApi(
      this.http
        .post<RespuestaActivacionDeMovil>(ruta, { codigo, plataforma: equipo.plataforma })
        .pipe(tap({ error: (e: { status?: number }) => (estado = e.status ?? 0) })),
      { ...MENSAJES_SYN, 'syn.activacion.no_valida': MENSAJE_EQUIPO_CODIGO_NO_VALIDO },
    );
    this.enviando.set(false);
    // El código no se conserva en ningún caso.
    this.codigo.set('');
    if (!r.ok) {
      this.error.set(estado === 429 ? MENSAJE_EQUIPO_DEMASIADOS_INTENTOS : r.error.mensaje);
      return;
    }
    // La descarga solo se ofrece si es la de esta API (contrato de IT-854).
    if (!r.valor.descarga.startsWith(`${ruta}/`)) {
      this.error.set(MENSAJE_SERVIDOR);
      return;
    }
    this.descargado.set(false);
    this.entrega.set({ contrasena: r.valor.contrasena, descarga: r.valor.descarga });
    this.enfocarTitulo();
  }

  protected async copiarDireccion(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.direccion);
      this.avisoCopia.set('Dirección copiada.');
    } catch {
      this.avisoCopia.set('No se pudo copiar. Escribe la dirección que ves aquí.');
    }
  }

  /** El enlace sirve una vez: tras usarlo se retira, para que un segundo toque no lleve a un 404. */
  protected alDescargar(): void {
    // Después de que el navegador siga el enlace.
    setTimeout(() => this.descargado.set(true));
  }

  protected cerrar(): void {
    this.entrega.set(null);
    this.terminado.set(true);
    this.enfocarTitulo();
  }

  private enfocarTitulo(): void {
    afterNextRender(() => this.titulo().nativeElement.focus(), { injector: this.injector });
  }
}
