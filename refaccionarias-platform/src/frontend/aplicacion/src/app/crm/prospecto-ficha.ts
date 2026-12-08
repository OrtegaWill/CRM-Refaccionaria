import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  CrmServicio,
  type CambioDeProspecto,
  type ErrorDeApi,
  type Prospecto,
  type ResultadoApi,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { AreaDeTexto } from './area-de-texto';
import { AYUDA_DE_TEXTO, fechaCorta } from './etiquetas';
import { PERMISOS_CRM } from './permisos';

export interface DatosDeProspectoFicha {
  /** El id del tercero. */
  readonly id: string;
  /** Lo que ya se leyó en la lista; la ficha lo relee. */
  readonly prospecto?: Prospecto;
}

type Modo = 'ver' | 'corregir';
type Cuerpo = { modo: 'corregir'; cambio: CambioDeProspecto } | { modo: 'convertir' };

const CAMPOS = ['origen', 'interes', 'calificacion'] as const;
type Clave = (typeof CAMPOS)[number];
const MAXIMOS: Readonly<Record<Clave, number>> = { origen: 80, interes: 500, calificacion: 40 };

/**
 * Ficha de un prospecto en panel (SPEC-CRM-002 §6.1 y §6.2; US-CRM-010). Corregir manda solo lo que cambió, `null` si se
 * vació, y la `version`; un 409 no se reenvía: se vuelve a leer y lo escrito se conserva. Convertir pide confirmación, agrega
 * el rol `cliente` y conserva `prospecto`. El texto libre vive solo en la señal, nunca en la dirección. Sin
 * `crm.oportunidad.administrar` no hay acciones.
 */
@Component({
  selector: 'app-prospecto-ficha',
  imports: [Aviso, AreaDeTexto, Boton, Campo, Insignia],
  template: `
    <section class="formulario" aria-label="Prospecto">
      @if (cargando()) {
        <p data-cargando>Cargando…</p>
      } @else if (prospecto(); as p) {
        <dl class="resumen-lista" data-resumen>
          <div>
            <dt>Nombre</dt>
            <dd>{{ p.tercero.nombre }}</dd>
          </div>
          <div>
            <dt>Origen</dt>
            <dd data-origen>{{ p.origen ?? 'Sin dato' }}</dd>
          </div>
          <div>
            <dt>Calificación</dt>
            <dd data-calificacion>{{ p.calificacion ?? 'Sin dato' }}</dd>
          </div>
          <div>
            <dt>Registrado</dt>
            <dd>{{ fechaCorta(p.registradoEn) }}</dd>
          </div>
        </dl>
        <p class="texto-libre" data-interes>{{ p.interes ?? 'Sin interés anotado.' }}</p>
        @if (p.convertidoEn) {
          <ui-insignia tono="correcto" texto="Ya es cliente" />
        } @else {
          <ui-insignia tono="informacion" texto="Prospecto" />
        }
      }

      @if (cambios()) {
        <ui-aviso tono="advertencia" data-cambios titulo="Otra persona cambió este prospecto">
          Se actualizó con lo vigente. Lo que escribió se conserva; revise y vuelva a guardar.
        </ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si el cambio se guardó: no llegó la respuesta. Repita el mismo envío; no se
          duplicará.
          <button uiBoton type="button" data-reintentar (click)="reintentar()">
            Repetir el envío
          </button>
        </ui-aviso>
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }

      @if (prospecto(); as p) {
        @if (modo() === 'ver') {
          @if (puedeEscribir()) {
            <div class="acciones">
              <button
                uiBoton
                type="button"
                data-corregir
                [disabled]="bloqueado()"
                (click)="entrar()"
              >
                Corregir
              </button>
              @if (!p.convertidoEn) {
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  data-convertir
                  [disabled]="bloqueado()"
                  (click)="convertir()"
                >
                  Convertir en cliente
                </button>
              }
            </div>
          }
        } @else {
          <form class="formulario" novalidate (submit)="guardar($event)">
            <ui-campo
              etiqueta="Origen"
              [(valor)]="origen"
              [error]="errores().origen"
              [deshabilitado]="bloqueado()"
            />
            <ui-campo
              etiqueta="Calificación"
              [(valor)]="calificacion"
              [error]="errores().calificacion"
              [deshabilitado]="bloqueado()"
            />
            <app-area-de-texto
              etiqueta="Interés"
              [(valor)]="interes"
              [ayuda]="ayuda"
              [error]="errores().interes"
              [deshabilitado]="bloqueado()"
            />
            <div class="acciones">
              <button uiBoton type="button" variante="fantasma" (click)="salir()">Volver</button>
              <button uiBoton type="submit" variante="primario" [disabled]="bloqueado()">
                Guardar
              </button>
            </div>
          </form>
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProspectoFicha {
  private readonly api = inject(CrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly ref = inject<RefSuperposicion<Prospecto>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeProspectoFicha;
  private readonly envio = new EnvioCongelado<Cuerpo, ResultadoApi<Prospecto>>();

  protected readonly fechaCorta = fechaCorta;
  protected readonly ayuda = AYUDA_DE_TEXTO;
  protected readonly prospecto = signal<Prospecto | null>(this.datos.prospecto ?? null);
  protected readonly cargando = signal(this.datos.prospecto === undefined);
  protected readonly modo = signal<Modo>('ver');
  protected readonly puedeEscribir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarOportunidades),
  );
  protected readonly origen = signal('');
  protected readonly calificacion = signal('');
  protected readonly interes = signal('');
  protected readonly errores = signal<Readonly<Record<Clave, string | null>>>({
    origen: null,
    calificacion: null,
    interes: null,
  });
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cambios = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());
  private huboCambio = false;
  private ultimoModo: 'corregir' | 'convertir' = 'corregir';

  constructor() {
    this.llenar(this.datos.prospecto);
    if (!this.datos.prospecto) void this.leer();
    const hay = () =>
      this.porConfirmar() ||
      this.ocupado() ||
      (this.modo() === 'corregir' && this.loEscrito() !== null);
    capturaDeLaSesion(hay, () => this.ref.cerrar(this.huboCambio ? this.prospecto()! : undefined));
    guardarCierreDelPanel(this.ref, hay);
  }

  private llenar(p: Prospecto | undefined | null): void {
    this.origen.set(p?.origen ?? '');
    this.calificacion.set(p?.calificacion ?? '');
    this.interes.set(p?.interes ?? '');
  }

  private async leer(): Promise<void> {
    const r = await this.api.obtenerProspecto(this.datos.id);
    this.cargando.set(false);
    if (r.ok) {
      this.prospecto.set(r.valor);
      this.llenar(r.valor);
    } else this.error.set(r.error);
  }

  protected entrar(): void {
    this.error.set(null);
    this.cambios.set(false);
    this.modo.set('corregir');
  }

  protected salir(): void {
    if (this.bloqueado()) return;
    this.modo.set('ver');
    this.error.set(null);
    this.llenar(this.prospecto());
  }

  /** Lo que cambió respecto de lo vigente; `null` si no hay nada. Vaciado va como `null`. */
  private loEscrito(): Omit<CambioDeProspecto, 'version'> | null {
    const p = this.prospecto();
    if (!p) return null;
    const valores: Readonly<Record<Clave, string>> = {
      origen: this.origen().trim(),
      calificacion: this.calificacion().trim(),
      interes: this.interes().trim(),
    };
    const c: Partial<Record<Clave, string | null>> = {};
    for (const k of CAMPOS) {
      const antes = p[k] ?? '';
      if (valores[k] !== antes) c[k] = valores[k] === '' ? null : valores[k];
    }
    return Object.keys(c).length === 0 ? null : c;
  }

  private validar(): CambioDeProspecto | null {
    const c = this.loEscrito();
    const e: Record<Clave, string | null> = { origen: null, calificacion: null, interes: null };
    for (const k of CAMPOS) {
      const v = c?.[k];
      if (typeof v === 'string' && v.length > MAXIMOS[k])
        e[k] = `Admite hasta ${MAXIMOS[k]} caracteres.`;
    }
    this.errores.set(e);
    if (e.origen || e.calificacion || e.interes) return null;
    return { ...(c ?? {}), version: this.prospecto()!.version };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || !this.prospecto()) return;
    this.error.set(null);
    const cambio = this.validar();
    if (!cambio) return;
    // Sin cambios reales no se manda nada: el servidor tampoco subiría la versión.
    if (this.loEscrito() === null) {
      this.modo.set('ver');
      return;
    }
    await this.enviar({ modo: 'corregir', cambio });
  }

  protected async convertir(): Promise<void> {
    if (this.bloqueado() || !this.prospecto()) return;
    const p = this.prospecto()!;
    const si = await confirmar(this.superposicion, {
      titulo: 'Convertir en cliente',
      mensaje: `«${p.tercero.nombre}» pasará a ser cliente. Conserva su historia de prospecto y sus oportunidades abiertas.`,
      textoConfirmar: 'Convertir',
    });
    if (si) await this.enviar({ modo: 'convertir' });
  }

  private async enviar(cuerpo: Cuerpo): Promise<void> {
    const id = this.datos.id;
    this.ultimoModo = cuerpo.modo;
    this.ocupado.set(true);
    const r = await this.envio.enviar(cuerpo, (k) =>
      cuerpo.modo === 'convertir'
        ? this.api.convertirProspecto(id, k)
        : this.api.corregirProspecto(id, cuerpo.cambio, k),
    );
    this.ocupado.set(false);
    if (r) await this.resolver(r.destino, r.resultado, cuerpo.modo);
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    const r = await this.envio.reintentar();
    this.ocupado.set(false);
    if (r) await this.resolver(r.destino, r.resultado, this.ultimoModo);
  }

  private async resolver(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    resultado: ResultadoApi<Prospecto>,
    modo: 'corregir' | 'convertir',
  ): Promise<void> {
    if (destino === 'por-confirmar') return;
    if (resultado.ok) {
      this.huboCambio = true;
      this.notificaciones.mostrar(
        modo === 'convertir' ? 'Prospecto convertido en cliente' : 'Prospecto actualizado',
      );
      this.ref.cerrar(resultado.valor);
      return;
    }
    const e = resultado.error;
    if (e.recargar || e.codigo === 'crm.prospecto.ya_es_cliente') {
      // No se reenvía: se vuelve a leer lo vigente, se conserva lo escrito y lo no tocado toma lo vigente.
      const antes = this.prospecto()!;
      const nueva = await this.api.obtenerProspecto(antes.tercero.id);
      if (nueva.ok) {
        for (const [k, s] of [
          ['origen', this.origen],
          ['calificacion', this.calificacion],
          ['interes', this.interes],
        ] as const)
          if (s().trim() === (antes[k] ?? '')) s.set(nueva.valor[k] ?? '');
        this.prospecto.set(nueva.valor);
        this.huboCambio = true;
        this.cambios.set(e.recargar === true);
        if (!e.recargar) this.modo.set('ver');
      }
    }
    this.error.set(e);
  }
}
