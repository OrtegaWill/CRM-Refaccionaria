import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  CrmServicio,
  type CambioDeOportunidad,
  type ErrorDeApi,
  type Etapa,
  type MotivoDeCrm,
  type Oportunidad,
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
import { Selector } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { aDecimal, soloCambios } from '../ter-cat/comun';
import { fechaCorta } from './etiquetas';
import { esFechaReal } from './fechas';
import { PERMISOS_CRM } from './permisos';

export interface DatosDeOportunidadFicha {
  readonly id: string;
  /** Lo ya leído en la lista; la ficha la relee para traer el historial. */
  readonly oportunidad?: Oportunidad;
}

type Modo = 'ver' | 'avanzar' | 'perder' | 'corregir' | 'ganar-con-cotizacion';

/** Tipo de documento relacionado de una cotización de Ventas (`CotizacionDeOrigen.TipoDeOrigen`). */
export const TIPO_COTIZACION = 'ven.cotizacion';
const ES_GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
type Cuerpo =
  | { modo: 'avanzar'; etapaId: string; probabilidad?: number }
  | { modo: 'ganar'; cotizacionId?: string }
  | { modo: 'corregir'; cambio: Omit<CambioDeOportunidad, 'version'> }
  | { modo: 'perder'; motivoId: string };

export const ESTADO_DE_OPORTUNIDAD = {
  abierta: { texto: 'Abierta', tono: 'informacion' },
  ganada: { texto: 'Ganada', tono: 'correcto' },
  perdida: { texto: 'Perdida', tono: 'peligro' },
} as const;

/** Dinero con su moneda, sin convertir entre monedas (no hay tipo de cambio). */
export const dinero = (monto: number, moneda: string): string =>
  `${new Intl.NumberFormat('es-MX', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(monto)} ${moneda}`;

/**
 * Ficha de una oportunidad en panel (SPEC-CRM-002 §6; US-CRM-011; BR-CRM-003 y BR-CRM-004). Avanzar a otra etapa abierta,
 * ganar (no crea venta ni cotización) y perder con motivo obligatorio, todas con `version` y clave. Cerrada es definitiva:
 * no hay acciones. Un 409 no se reenvía: se vuelve a leer lo vigente y se avisa. La etapa y la probabilidad las da el
 * servidor; los motivos y las etapas son del negocio y no se siembran.
 */
@Component({
  selector: 'app-oportunidad-ficha',
  imports: [Aviso, Boton, Campo, Insignia, Selector],
  template: `
    <section class="formulario" aria-label="Oportunidad">
      @if (cargando()) {
        <p data-cargando>Cargando…</p>
      } @else if (oportunidad(); as o) {
        <p class="texto-libre" data-titulo>{{ o.titulo }}</p>
        <dl class="resumen-lista" data-resumen>
          <div>
            <dt>Cliente</dt>
            <dd>{{ o.tercero.nombre }}</dd>
          </div>
          <div>
            <dt>Monto estimado</dt>
            <dd data-monto>{{ dinero(o.montoEstimado, o.moneda) }}</dd>
          </div>
          <div>
            <dt>Etapa</dt>
            <dd data-etapa>{{ o.etapa?.nombre ?? 'Sin etapa' }}</dd>
          </div>
          <div>
            <dt>Probabilidad</dt>
            <dd data-probabilidad>{{ o.probabilidad }} %</dd>
          </div>
          @if (o.fechaEsperada) {
            <div>
              <dt>Fecha esperada</dt>
              <dd>{{ fechaCorta(o.fechaEsperada) }}</dd>
            </div>
          }
          <div>
            <dt>Responsable</dt>
            <dd>{{ o.responsable.nombre }}</dd>
          </div>
          @if (o.relacionado; as r) {
            <div>
              <dt>Documento</dt>
              <dd>{{ r.folio }}</dd>
            </div>
          }
        </dl>
        <ui-insignia [tono]="estados[o.estado].tono" [texto]="estados[o.estado].texto" />
        @if (o.historial?.length) {
          <ol class="linea" data-historial aria-label="Historial de etapas">
            @for (h of o.historial; track h.versionResultante) {
              <li>
                <span>
                  {{ h.etapaAnterior?.nombre ?? 'Alta' }} → {{ h.etapaNueva?.nombre ?? '—' }}
                </span>
                <span class="meta">{{ h.usuario.nombre }}</span>
              </li>
            }
          </ol>
        }
      }

      @if (cambio()) {
        <ui-aviso tono="advertencia" data-cambios titulo="Otra persona cambió esta oportunidad">
          Se actualizó con lo vigente: revise y repita la acción si todavía aplica.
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

      @if (oportunidad(); as o) {
        @if (modo() === 'ver') {
          @if (puedeEscribir() && o.estado === 'abierta') {
            <div class="acciones">
              <button
                uiBoton
                type="button"
                data-avanzar
                [disabled]="bloqueado()"
                (click)="entrar('avanzar')"
              >
                Avanzar
              </button>
              <button
                uiBoton
                type="button"
                data-corregir
                [disabled]="bloqueado()"
                (click)="entrar('corregir')"
              >
                Corregir
              </button>
              <button
                uiBoton
                type="button"
                data-perder
                [disabled]="bloqueado()"
                (click)="entrar('perder')"
              >
                Perder
              </button>
              <button
                uiBoton
                type="button"
                variante="primario"
                data-ganar
                [disabled]="bloqueado()"
                (click)="ganar()"
              >
                Ganar
              </button>
              <button
                uiBoton
                type="button"
                data-ganar-con-cotizacion
                [disabled]="bloqueado()"
                (click)="entrar('ganar-con-cotizacion')"
              >
                Ganar con cotización
              </button>
            </div>
          }
        } @else {
          <form class="formulario" novalidate (submit)="guardar($event)">
            @if (modo() === 'avanzar') {
              <ui-selector
                etiqueta="Etapa nueva"
                [opciones]="opcionesDeEtapa()"
                [(valor)]="etapaId"
                [error]="errorCampo()"
                [deshabilitado]="bloqueado()"
              />
              <ui-campo
                etiqueta="Probabilidad (0 a 100, vacía: la de la etapa)"
                [(valor)]="probabilidad"
                [error]="errorProbabilidad()"
                [deshabilitado]="bloqueado()"
              />
            } @else if (modo() === 'corregir') {
              @if (errorCampo(); as sin) {
                <ui-aviso tono="advertencia" data-sin-cambios>{{ sin }}</ui-aviso>
              }
              <ui-campo
                etiqueta="Título"
                [(valor)]="titulo"
                [error]="errores().titulo ?? null"
                [deshabilitado]="bloqueado()"
              />
              <ui-campo
                etiqueta="Monto estimado"
                [(valor)]="monto"
                [error]="errores().monto ?? null"
                [deshabilitado]="bloqueado()"
              />
              <ui-campo
                etiqueta="Moneda (tres letras)"
                [(valor)]="moneda"
                [error]="errores().moneda ?? null"
                [deshabilitado]="bloqueado()"
              />
              <ui-campo
                etiqueta="Fecha esperada (AAAA-MM-DD, vacía: sin fecha)"
                [(valor)]="fecha"
                [error]="errores().fecha ?? null"
                [deshabilitado]="bloqueado()"
              />
              <ui-campo
                etiqueta="Probabilidad (0 a 100)"
                [(valor)]="probabilidad"
                [error]="errores().probabilidad ?? errorProbabilidad()"
                [deshabilitado]="bloqueado()"
              />
            } @else if (modo() === 'ganar-con-cotizacion') {
              <ui-campo
                etiqueta="Identificador de la cotización"
                [(valor)]="cotizacionId"
                [error]="errorCampo()"
                [deshabilitado]="bloqueado()"
              />
            } @else if (motivos().length === 0) {
              <ui-aviso tono="advertencia" data-sin-motivos>
                No hay motivos de pérdida configurados. Pida a quien administra el catálogo que los
                dé de alta.
              </ui-aviso>
            } @else {
              <ui-selector
                etiqueta="Motivo de la pérdida"
                [opciones]="opcionesDeMotivo()"
                [(valor)]="motivoId"
                [error]="errorCampo()"
                [deshabilitado]="bloqueado()"
              />
            }
            <div class="acciones">
              <button uiBoton type="button" variante="fantasma" (click)="salir()">Volver</button>
              <button uiBoton type="submit" variante="primario" [disabled]="bloqueado()">
                {{ textoDelEnvio() }}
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
export class OportunidadFicha {
  private readonly api = inject(CrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly ref = inject<RefSuperposicion<Oportunidad>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeOportunidadFicha;
  private readonly envio = new EnvioCongelado<Cuerpo, ResultadoApi<Oportunidad>>();

  protected readonly fechaCorta = fechaCorta;
  protected readonly dinero = dinero;
  protected readonly estados = ESTADO_DE_OPORTUNIDAD;
  protected readonly oportunidad = signal<Oportunidad | null>(this.datos.oportunidad ?? null);
  protected readonly cargando = signal(true);
  protected readonly modo = signal<Modo>('ver');
  protected readonly puedeEscribir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.administrarOportunidades),
  );
  protected readonly etapas = signal<readonly Etapa[]>([]);
  protected readonly motivos = signal<readonly MotivoDeCrm[]>([]);
  protected readonly etapaId = signal<string | null>(null);
  protected readonly motivoId = signal<string | null>(null);
  protected readonly probabilidad = signal('');
  protected readonly titulo = signal('');
  protected readonly monto = signal('');
  protected readonly moneda = signal('');
  protected readonly fecha = signal('');
  protected readonly cotizacionId = signal('');
  protected readonly errores = signal<
    Partial<Record<'titulo' | 'monto' | 'moneda' | 'fecha' | 'probabilidad', string>>
  >({});
  protected readonly textoDelEnvio = computed(
    () =>
      ({
        perder: 'Perder oportunidad',
        corregir: 'Guardar cambios',
        'ganar-con-cotizacion': 'Ganar',
        avanzar: 'Avanzar',
        ver: '',
      })[this.modo()],
  );
  protected readonly errorCampo = signal<string | null>(null);
  protected readonly errorProbabilidad = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cambio = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());
  /** Solo etapas abiertas y activas, distintas de la actual, en su orden. */
  protected readonly opcionesDeEtapa = computed(() =>
    this.etapas()
      .filter((e) => e.tipo === 'abierta' && e.activa && e.id !== this.oportunidad()?.etapa?.id)
      .map((e) => ({ valor: e.id, etiqueta: e.nombre })),
  );
  protected readonly opcionesDeMotivo = computed(() =>
    this.motivos().map((m) => ({ valor: m.id, etiqueta: m.descripcion })),
  );
  private huboCambio = false;
  private ultimo: Cuerpo | null = null;

  constructor() {
    void this.leer();
    const hay = () =>
      this.porConfirmar() ||
      this.ocupado() ||
      (this.modo() === 'avanzar' &&
        (this.etapaId() !== null || this.probabilidad().trim() !== '')) ||
      (this.modo() === 'perder' && this.motivoId() !== null) ||
      (this.modo() === 'corregir' && this.loEscrito() !== null) ||
      (this.modo() === 'ganar-con-cotizacion' && this.cotizacionId().trim() !== '');
    capturaDeLaSesion(hay, () =>
      this.ref.cerrar(this.huboCambio ? this.oportunidad()! : undefined),
    );
    guardarCierreDelPanel(this.ref, hay);
  }

  private async leer(): Promise<void> {
    const r = await this.api.obtenerOportunidad(this.datos.id);
    this.cargando.set(false);
    if (r.ok) this.oportunidad.set(r.valor);
    else this.error.set(r.error);
  }

  protected async entrar(
    modo: 'avanzar' | 'perder' | 'corregir' | 'ganar-con-cotizacion',
  ): Promise<void> {
    this.error.set(null);
    this.errores.set({});
    this.cotizacionId.set('');
    const o = this.oportunidad();
    if (modo === 'corregir' && o) {
      this.titulo.set(o.titulo);
      this.monto.set(String(o.montoEstimado));
      this.moneda.set(o.moneda);
      this.fecha.set(o.fechaEsperada ?? '');
      this.probabilidad.set(String(o.probabilidad));
    }
    if (modo === 'corregir' || modo === 'ganar-con-cotizacion') {
      this.cambio.set(false);
      this.modo.set(modo);
      return;
    }
    this.cambio.set(false);
    this.etapaId.set(null);
    this.motivoId.set(null);
    this.probabilidad.set('');
    this.modo.set(modo);
    if (modo === 'avanzar') {
      const r = await this.api.listarEtapas();
      if (r.ok) this.etapas.set(r.valor.datos);
      else this.error.set(r.error);
    } else {
      const r = await this.api.listarMotivosDePerdida();
      if (r.ok) this.motivos.set(r.valor);
      else this.error.set(r.error);
    }
  }

  protected salir(): void {
    if (this.bloqueado()) return;
    this.modo.set('ver');
    this.error.set(null);
  }

  /** Lo corregido, ya validado: solo lo que cambió. `null` si no hay cambios; los errores quedan en `errores`. */
  private cambios(): Omit<CambioDeOportunidad, 'version'> | null {
    const o = this.oportunidad()!;
    const e: Partial<Record<'titulo' | 'monto' | 'moneda' | 'fecha' | 'probabilidad', string>> = {};
    const titulo = this.titulo().trim();
    if (titulo === '') e.titulo = 'Escriba el título.';
    else if (titulo.length > 200) e.titulo = 'Admite hasta 200 caracteres.';
    const monto = aDecimal(this.monto());
    if (monto === null || !/^\d+(\.\d{1,2})?$/.test(this.monto().trim()))
      e.monto = 'Escriba un número con punto decimal y dos decimales como máximo.';
    else if (monto > 999_999_999_999.99) e.monto = 'El monto es demasiado grande.';
    const moneda = this.moneda().trim();
    if (!/^[A-Z]{3}$/.test(moneda)) e.moneda = 'Escriba tres letras mayúsculas, como MXN.';
    const fecha = this.fecha().trim();
    if (fecha !== '' && !esFechaReal(fecha)) e.fecha = 'Escriba una fecha válida: AAAA-MM-DD.';
    const p = this.probabilidad().trim();
    if (!/^\d{1,3}$/.test(p) || Number(p) > 100) e.probabilidad = 'Escriba un entero de 0 a 100.';
    this.errores.set(e);
    if (Object.keys(e).length > 0) return null;
    return soloCambios(
      {
        titulo,
        montoEstimado: monto ?? 0,
        moneda,
        fechaEsperada: fecha === '' ? null : fecha,
        probabilidad: Number(p),
      },
      o,
    );
  }

  /** Lo que la persona cambió respecto de la oportunidad, sin validar; `null` si no cambió nada. */
  private loEscrito(): object | null {
    const o = this.oportunidad();
    if (!o) return null;
    const cambio = soloCambios(
      {
        titulo: this.titulo().trim(),
        montoEstimado: this.monto().trim(),
        moneda: this.moneda().trim(),
        fechaEsperada: this.fecha().trim() === '' ? null : this.fecha().trim(),
        probabilidad: this.probabilidad().trim(),
      },
      { ...o, montoEstimado: String(o.montoEstimado), probabilidad: String(o.probabilidad) },
    );
    return Object.keys(cambio).length === 0 ? null : cambio;
  }

  private validar(): Cuerpo | null {
    this.errorCampo.set(null);
    this.errorProbabilidad.set(null);
    if (this.modo() === 'corregir') {
      const c = this.cambios();
      if (c === null) return null;
      if (Object.keys(c).length === 0) {
        this.errorCampo.set('No hay cambios que guardar.');
        return null;
      }
      return { modo: 'corregir', cambio: c };
    }
    if (this.modo() === 'ganar-con-cotizacion') {
      const id = this.cotizacionId().trim();
      if (!ES_GUID.test(id)) {
        this.errorCampo.set(
          'Escriba el identificador de la cotización (formato de 36 caracteres).',
        );
        return null;
      }
      return { modo: 'ganar', cotizacionId: id };
    }
    if (this.modo() === 'perder') {
      const m = this.motivoId();
      if (!m) {
        this.errorCampo.set('Elija el motivo de la pérdida.');
        return null;
      }
      return { modo: 'perder', motivoId: m };
    }
    const e = this.etapaId();
    if (!e) this.errorCampo.set('Elija la etapa a la que avanza.');
    const texto = this.probabilidad().trim();
    let probabilidad: number | undefined;
    if (texto !== '') {
      if (!/^\d{1,3}$/.test(texto) || Number(texto) > 100)
        this.errorProbabilidad.set('Escriba un entero de 0 a 100.');
      else probabilidad = Number(texto);
    }
    if (!e || this.errorProbabilidad()) return null;
    return { modo: 'avanzar', etapaId: e, ...(probabilidad === undefined ? {} : { probabilidad }) };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || !this.oportunidad()) return;
    this.error.set(null);
    const cuerpo = this.validar();
    if (cuerpo) await this.enviar(cuerpo);
  }

  protected async ganar(): Promise<void> {
    const o = this.oportunidad();
    if (this.bloqueado() || !o) return;
    const si = await confirmar(this.superposicion, {
      titulo: 'Ganar oportunidad',
      mensaje: `«${o.titulo}» se marca como ganada. No crea una venta ni una cotización y ya no se puede reabrir.`,
      textoConfirmar: 'Ganar',
    });
    if (si) await this.enviar({ modo: 'ganar' });
  }

  private llamada(c: Cuerpo): (clave: string) => Promise<ResultadoApi<Oportunidad>> {
    const o = this.oportunidad()!;
    const version = o.version;
    switch (c.modo) {
      case 'avanzar':
        return (k) =>
          this.api.avanzarOportunidad(
            o.id,
            {
              etapaId: c.etapaId,
              ...(c.probabilidad === undefined ? {} : { probabilidad: c.probabilidad }),
              version,
            },
            k,
          );
      case 'ganar':
        return (k) =>
          this.api.ganarOportunidad(
            o.id,
            c.cotizacionId
              ? { relacionado: { tipo: TIPO_COTIZACION, id: c.cotizacionId }, version }
              : { version },
            k,
          );
      case 'corregir':
        return (k) => this.api.corregirOportunidad(o.id, { ...c.cambio, version }, k);
      case 'perder':
        return (k) => this.api.perderOportunidad(o.id, { motivoId: c.motivoId, version }, k);
    }
  }

  private async enviar(cuerpo: Cuerpo): Promise<void> {
    this.ultimo = cuerpo;
    this.ocupado.set(true);
    const r = await this.envio.enviar(cuerpo, this.llamada(cuerpo));
    this.ocupado.set(false);
    if (r) await this.resolver(r.destino, r.resultado);
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    const r = await this.envio.reintentar();
    this.ocupado.set(false);
    if (r) await this.resolver(r.destino, r.resultado);
  }

  private async resolver(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    resultado: ResultadoApi<Oportunidad>,
  ): Promise<void> {
    if (destino === 'por-confirmar') return;
    if (resultado.ok) {
      this.huboCambio = true;
      this.notificaciones.mostrar(
        this.ultimo?.modo === 'ganar'
          ? 'Oportunidad ganada'
          : this.ultimo?.modo === 'perder'
            ? 'Oportunidad perdida'
            : this.ultimo?.modo === 'corregir'
              ? 'Oportunidad corregida'
              : 'Oportunidad avanzada',
      );
      this.ref.cerrar(resultado.valor);
      return;
    }
    const e = resultado.error;
    if (e.recargar || e.codigo === 'crm.oportunidad.transicion_invalida') {
      // 409: no se reenvía. Se vuelve a leer lo vigente y la persona decide si la acción todavía aplica.
      const nueva = await this.api.obtenerOportunidad(this.datos.id);
      if (nueva.ok) {
        this.oportunidad.set(nueva.valor);
        this.huboCambio = true;
        this.cambio.set(e.recargar === true);
        this.modo.set('ver');
      }
    }
    this.error.set(e);
  }
}
