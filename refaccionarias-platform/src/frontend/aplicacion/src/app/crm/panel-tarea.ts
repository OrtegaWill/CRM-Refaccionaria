import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import {
  CrmServicio,
  PendientesCrmServicio,
  type CambioDeTarea,
  type ErrorDeApi,
  type Persona,
  type ResultadoApi,
  type Tarea,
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
} from '@ui';
import { Selector } from '@ui/pesados';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { AreaDeTexto } from './area-de-texto';
import { AYUDA_DE_TEXTO, SITUACION, fechaCorta } from './etiquetas';
import { esFechaReal } from './fechas';
import { PERMISOS_CRM } from './permisos';

export interface DatosDelPanelDeTarea {
  readonly tarea: Tarea;
}

type Modo = 'ver' | 'cerrar' | 'corregir' | 'reasignar';
type Cuerpo =
  | { modo: 'cerrar'; resultado: string; version: number }
  | { modo: 'corregir'; cambio: CambioDeTarea }
  | { modo: 'reasignar'; responsableId: string; version: number };

/** Lo que cambió entre lo que se veía y lo vigente, para mostrarlo tras un 409 (punto 10, «Conflicto»). */
export function cambiosDeTarea(antes: Tarea, ahora: Tarea): string[] {
  const c: string[] = [];
  if (antes.asunto !== ahora.asunto) c.push(`El asunto ahora es «${ahora.asunto}».`);
  if (antes.fechaCompromiso !== ahora.fechaCompromiso)
    c.push(`La fecha ahora es ${fechaCorta(ahora.fechaCompromiso)}.`);
  if (antes.responsable.id !== ahora.responsable.id)
    c.push(`El responsable ahora es ${ahora.responsable.nombre}.`);
  if (antes.estado !== ahora.estado && ahora.estado === 'cerrada')
    c.push('La tarea ya está cerrada.');
  return c;
}

/**
 * Panel de una tarea (SPEC-CRM-001 §6.1, punto 10): el renglón abre este panel con «Cerrar», «Corregir» y «Reasignar».
 * - Solo `crm.actividad.registrar` ve las acciones; con solo consulta no hay ninguna de escribir.
 * - Cada acción lleva `version`. Un 409 no se reenvía: se vuelve a leer la tarea, se muestra lo que cambió y lo
 *   escrito se conserva (punto 10, «Conflicto»).
 * - Respuesta perdida: el envío queda congelado y se repite igual con la misma clave (L27).
 * - `vencimiento` y la situación vienen del servidor; aquí no se calculan.
 */
@Component({
  selector: 'app-panel-tarea',
  imports: [Aviso, AreaDeTexto, Boton, Campo, Insignia, Selector],
  template: `
    <section class="formulario" aria-label="Tarea">
      <dl class="resumen-lista" data-resumen>
        <div>
          <dt>Cliente</dt>
          <dd>{{ tarea().tercero.nombre }}</dd>
        </div>
        <div>
          <dt>Responsable</dt>
          <dd>{{ tarea().responsable.nombre }}</dd>
        </div>
        <div>
          <dt>Compromiso</dt>
          <dd>{{ fechaCorta(tarea().fechaCompromiso) }}</dd>
        </div>
        @if (tarea().relacionado; as r) {
          <div>
            <dt>Documento</dt>
            <dd>{{ r.folio }}</dd>
          </div>
        }
      </dl>
      <p class="texto-libre" data-asunto>{{ tarea().asunto }}</p>
      @if (tarea().vencimiento; as v) {
        <ui-insignia [tono]="situacion[v].tono" [texto]="situacion[v].texto" />
      } @else {
        <ui-insignia tono="neutra" texto="Cerrada" />
      }
      @if (tarea().resultado; as res) {
        <p class="texto-libre" data-resultado>Resultado: {{ res }}</p>
      }

      @if (cambios().length > 0) {
        <ui-aviso tono="advertencia" data-cambios titulo="Otra persona cambió esta tarea">
          Se actualizó con lo vigente. Lo que escribió se conserva; revise y vuelva a guardar.
          @for (c of cambios(); track c) {
            <span class="texto" data-cambio>{{ c }}</span>
          }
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

      @if (modo() === 'ver') {
        @if (puedeEscribir() && tarea().estado === 'abierta') {
          <div class="acciones">
            <button uiBoton type="button" data-corregir (click)="entrar('corregir')">
              Corregir
            </button>
            <button uiBoton type="button" data-reasignar (click)="entrar('reasignar')">
              Reasignar
            </button>
            <button
              uiBoton
              type="button"
              variante="primario"
              data-cerrar
              (click)="entrar('cerrar')"
            >
              Cerrar
            </button>
          </div>
        }
      } @else {
        <form class="formulario" novalidate (submit)="guardar($event)">
          @switch (modo()) {
            @case ('cerrar') {
              <app-area-de-texto
                etiqueta="Resultado"
                [(valor)]="resultado"
                [ayuda]="ayuda"
                [error]="errorResultado()"
                [deshabilitado]="bloqueado()"
              />
            }
            @case ('corregir') {
              <ui-campo
                etiqueta="Asunto"
                [(valor)]="asunto"
                [error]="errorAsunto()"
                [deshabilitado]="bloqueado()"
              />
              <ui-campo
                etiqueta="Fecha de compromiso (AAAA-MM-DD)"
                [(valor)]="fecha"
                [error]="errorFecha()"
                [deshabilitado]="bloqueado()"
              />
            }
            @case ('reasignar') {
              <ui-selector
                etiqueta="Nuevo responsable"
                marcador="Elija una persona"
                [buscable]="true"
                [opciones]="opcionesDeResponsable()"
                [(valor)]="responsableId"
                [error]="errorResponsable()"
                [deshabilitado]="bloqueado()"
              />
            }
          }
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" (click)="salir()">Volver</button>
            <button uiBoton type="submit" variante="primario" [disabled]="bloqueado()">
              Guardar
            </button>
          </div>
        </form>
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PanelDeTarea {
  private readonly api = inject(CrmServicio);
  private readonly pendientes = inject(PendientesCrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly ref = inject<RefSuperposicion<Tarea>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelPanelDeTarea;
  private readonly envio = new EnvioCongelado<Cuerpo, ResultadoApi<Tarea>>();

  protected readonly fechaCorta = fechaCorta;
  protected readonly situacion = SITUACION;
  protected readonly ayuda = AYUDA_DE_TEXTO;

  protected readonly tarea = signal<Tarea>(this.datos.tarea);
  protected readonly modo = signal<Modo>('ver');
  protected readonly puedeEscribir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.registrar),
  );

  protected readonly resultado = signal('');
  protected readonly asunto = signal(this.datos.tarea.asunto);
  protected readonly fecha = signal(this.datos.tarea.fechaCompromiso);
  protected readonly responsableId = signal<string | null>(null);
  private readonly responsables = signal<readonly Persona[]>([]);
  protected readonly opcionesDeResponsable = computed(() =>
    this.responsables()
      .filter((p) => p.id !== this.tarea().responsable.id)
      .map((p) => ({ valor: p.id, etiqueta: p.nombre })),
  );

  protected readonly errorResultado = signal<string | null>(null);
  protected readonly errorAsunto = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorResponsable = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly cambios = signal<readonly string[]>([]);
  protected readonly ocupado = signal(false);
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());
  private huboCambio = false;
  private cargaDeResponsables = false;

  constructor() {
    const hay = () =>
      this.porConfirmar() ||
      this.ocupado() ||
      (this.modo() === 'cerrar' && this.resultado().trim() !== '') ||
      (this.modo() === 'corregir' &&
        (this.asunto() !== this.tarea().asunto || this.fecha() !== this.tarea().fechaCompromiso));
    capturaDeLaSesion(hay, () => this.ref.cerrar(this.huboCambio ? this.tarea() : undefined));
    guardarCierreDelPanel(this.ref, hay);
    effect(() => {
      if (this.modo() === 'reasignar') untracked(() => void this.cargarResponsables());
    });
  }

  private async cargarResponsables(): Promise<void> {
    if (this.cargaDeResponsables) return;
    this.cargaDeResponsables = true;
    const r = await this.api.listarResponsables({ pagina: 1, tamano: 100 });
    if (r.ok) this.responsables.set(r.valor.datos);
    else this.error.set(r.error);
  }

  protected entrar(modo: Modo): void {
    this.error.set(null);
    this.cambios.set([]);
    this.modo.set(modo);
  }

  protected salir(): void {
    if (this.bloqueado()) return;
    this.modo.set('ver');
    this.error.set(null);
  }

  private validar(): Cuerpo | null {
    this.errorResultado.set(null);
    this.errorAsunto.set(null);
    this.errorFecha.set(null);
    this.errorResponsable.set(null);
    const version = this.tarea().version;
    switch (this.modo()) {
      case 'cerrar': {
        const resultado = this.resultado().trim();
        if (resultado === '') {
          this.errorResultado.set('Escriba el resultado para cerrar la tarea.');
          return null;
        }
        return { modo: 'cerrar', resultado, version };
      }
      case 'corregir': {
        const t = this.tarea();
        const asunto = this.asunto().trim();
        const fecha = this.fecha().trim();
        if (asunto === '') this.errorAsunto.set('El asunto no puede quedar vacío.');
        if (!esFechaReal(fecha)) this.errorFecha.set('Escriba una fecha válida: AAAA-MM-DD.');
        if (this.errorAsunto() || this.errorFecha()) return null;
        const cambio: CambioDeTarea = {
          ...(asunto !== t.asunto ? { asunto } : {}),
          ...(fecha !== t.fechaCompromiso ? { fechaCompromiso: fecha } : {}),
          version,
        };
        return { modo: 'corregir', cambio };
      }
      case 'reasignar': {
        const id = this.responsableId();
        if (!id) {
          this.errorResponsable.set('Elija quién la atenderá.');
          return null;
        }
        return { modo: 'reasignar', responsableId: id, version };
      }
      default:
        return null;
    }
  }

  private llamada(c: Cuerpo): (clave: string) => Promise<ResultadoApi<Tarea>> {
    const id = this.tarea().id;
    switch (c.modo) {
      case 'cerrar':
        return (k) => this.api.cerrarTarea(id, { resultado: c.resultado, version: c.version }, k);
      case 'corregir':
        return (k) => this.api.corregirTarea(id, c.cambio, k);
      case 'reasignar':
        return (k) =>
          this.api.reasignarTarea(id, { responsableId: c.responsableId, version: c.version }, k);
    }
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    const cuerpo = this.validar();
    if (!cuerpo) return;
    // Corregir sin cambios reales no sale: el servidor tampoco subiría la versión.
    if (
      cuerpo.modo === 'corregir' &&
      cuerpo.cambio.asunto === undefined &&
      cuerpo.cambio.fechaCompromiso === undefined
    ) {
      this.modo.set('ver');
      return;
    }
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
    resultado: ResultadoApi<Tarea>,
  ): Promise<void> {
    if (destino === 'por-confirmar') return;
    if (resultado.ok) {
      this.huboCambio = true;
      this.notificaciones.mostrar('Tarea actualizada');
      void this.pendientes.refrescar();
      this.ref.cerrar(resultado.valor);
      return;
    }
    const e = resultado.error;
    if (e.recargar || e.codigo === 'crm.tarea.transicion_invalida') {
      // 409: no se reenvía. Se vuelve a leer, se muestra lo que cambió y lo escrito se conserva.
      const antes = this.tarea();
      const nueva = await this.api.obtenerTarea(antes.id);
      if (nueva.ok) {
        this.tarea.set(nueva.valor);
        this.huboCambio = true;
        this.cambios.set(cambiosDeTarea(antes, nueva.valor));
        if (nueva.valor.estado === 'cerrada') this.modo.set('ver');
        if (this.cambios().length === 0) this.error.set(e);
        return;
      }
    }
    this.error.set(e);
  }
}
