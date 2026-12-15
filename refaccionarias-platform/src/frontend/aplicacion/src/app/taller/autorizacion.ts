import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { ArchivosServicio, motivoDeRechazoDeArchivo } from '@nucleo/archivos/archivos.servicio';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import { claveNueva } from '@nucleo/idempotencia/idempotencia';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton, Campo } from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { MEDIO_TEXTO, estadoLegible, fechaHora } from './etiquetas';
import { EnvioDeOrden, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { FirmaEnPantalla } from './firma-pantalla';
import { PresupuestoServicio } from './presupuesto.servicio';
import {
  ENTIDAD_EVIDENCIA_DE_AUTORIZACION,
  type Autorizacion,
  type AutorizacionRegistrada,
  type CalculoDeVersion,
  type Medio,
  type Presupuesto,
  type Resultado,
} from './presupuesto.tipos';

type Decision = 'autorizada' | 'rechazada';
type Evidencia = 'firma' | 'archivo';
const MEDIOS: OpcionSegmentada<Medio>[] = (['presencial', 'telefono', 'mensaje'] as const).map(
  (valor) => ({ valor, etiqueta: MEDIO_TEXTO[valor] }),
);
const EVIDENCIAS: OpcionSegmentada<Evidencia>[] = [
  { valor: 'firma', etiqueta: 'Firma en pantalla' },
  { valor: 'archivo', etiqueta: 'Archivo' },
];
export const LARGO_DE_OBSERVACIONES = 1000;
export const LARGO_DE_MOTIVO_DE_CORRECCION = 300;

/**
 * Vista para que el cliente autorice, en todo o en parte, o rechace una versión (SPEC-TAL-002 §6.1 puntos 4 y 7), y
 * para corregir una autorización mal registrada. Cada línea pide una decisión explícita; el total de lo autorizado lo
 * calcula el servidor (L27) y nadie registra un total que no vio. Cambiar la elección borra la firma ya capturada. Sin
 * respuesta, el envío queda congelado y se repite igual; un conflicto se enseña y nunca se reenvía solo.
 */
@Component({
  selector: 'app-taller-autorizacion',
  imports: [Aviso, Boton, Campo, FirmaEnPantalla, Segmentado],
  template: `
    <section class="paso tarjeta" data-autorizacion aria-labelledby="titulo-autorizacion">
      <h3 id="titulo-autorizacion">
        {{ corrige() ? 'Corregir la autorización' : 'Autorización del cliente' }} · versión
        {{ presupuesto().version }}
      </h3>

      @if (registrada(); as r) {
        <div class="paso" data-resultado role="status">
          <ui-aviso tono="correcto">
            Autorización registrada. La orden quedó: {{ estado(r.ordenEstado) }}.
            @if (r.totalAutorizado !== undefined) {
              Total autorizado: {{ importe(r.totalAutorizado) }}.
            }
          </ui-aviso>
          @for (a of r.advertencias; track a.codigo) {
            <ui-aviso tono="advertencia">{{ a.mensaje }}</ui-aviso>
          }
          <ul class="lista" aria-label="Qué se reservó y qué falta">
            @for (l of r.lineas; track l.lineaId) {
              <li [attr.data-reserva]="l.lineaId">
                {{ descripcionDe(l.lineaId) }}: {{ estado(l.estado) }} · reservadas
                {{ l.reservada }} · por surtir {{ l.porSurtir }}
              </li>
            }
          </ul>
          <button uiBoton type="button" variante="primario" data-cerrar (click)="hecho.emit()">
            Cerrar
          </button>
        </div>
      } @else {
        @if (presupuesto().vigenteHasta; as v) {
          <p>Vigente hasta {{ v }}.</p>
        }
        <ul class="lista tarjetas" aria-label="Líneas por autorizar">
          @for (l of presupuesto().lineas; track l.id) {
            <li class="tarjeta">
              <fieldset [attr.data-linea]="l.id" [disabled]="bloqueada()">
                <legend>
                  {{ l.descripcion }} · {{ l.cantidades.presupuestada }} {{ l.unidad.nombre }}
                  @if (l.importe !== undefined) {
                    · {{ importe(l.importe) }}
                  }
                </legend>
                <label class="opcion">
                  <input
                    type="radio"
                    [name]="'decision-' + l.id"
                    data-autoriza
                    [checked]="decision(l.id) === 'autorizada'"
                    (change)="decidir(l.id, 'autorizada')"
                  />
                  Autoriza
                </label>
                <label class="opcion">
                  <input
                    type="radio"
                    [name]="'decision-' + l.id"
                    data-rechaza
                    [checked]="decision(l.id) === 'rechazada'"
                    (change)="decidir(l.id, 'rechazada')"
                  />
                  No autoriza
                </label>
              </fieldset>
            </li>
          }
        </ul>

        <p class="total" data-total aria-live="polite">
          @if (autorizadas().length === 0) {
            Total autorizado: nada seleccionado.
          } @else if (calculando()) {
            Calculando el total autorizado…
          } @else if (totalVigente(); as c) {
            Total autorizado: <strong>{{ importe(c.total) }}</strong>
          } @else {
            Total autorizado: sin calcular.
          }
        </p>
        @if (errorCalculo(); as e) {
          <ui-aviso tono="peligro" data-error-calculo>
            {{ e }}
            <button uiBoton type="button" data-recalcular (click)="calcular()">Reintentar</button>
          </ui-aviso>
        }

        <ui-campo
          etiqueta="Nombre de quien autoriza"
          [(valor)]="autorizo"
          [error]="errores()['autorizo'] ?? errorNombre()"
        />
        <ui-segmentado
          etiqueta="Medio"
          [opciones]="medios"
          [valor]="medio()"
          (valorChange)="elegirMedio($event)"
        />
        @if (errores()['medio']; as e) {
          <p class="error-campo" role="alert">{{ e }}</p>
        }

        @if (medio() === 'presencial') {
          <ui-segmentado etiqueta="Evidencia" [opciones]="evidencias" [(valor)]="modoEvidencia" />
        }
        @if (medio() === 'presencial' && modoEvidencia() === 'firma') {
          @if (firma()) {
            <p data-firma-lista>Firma capturada.</p>
          }
          <button
            uiBoton
            type="button"
            class="grande"
            data-abrir-firma
            [disabled]="bloqueada()"
            (click)="lienzoAbierto.set(true)"
          >
            {{ firma() ? 'Firmar de nuevo' : 'Firmar en pantalla' }}
          </button>
        } @else if (medio() && medio() !== 'telefono') {
          <div class="campo-nativo">
            <label for="evidencia-autorizacion">
              {{ medio() === 'mensaje' ? 'Captura del mensaje' : 'Hoja firmada' }} (imagen o PDF)
            </label>
            <input
              #entradaEvidencia
              id="evidencia-autorizacion"
              type="file"
              accept="image/jpeg,image/png,application/pdf"
              data-archivo
              (change)="alElegirArchivo($event)"
            />
            @if (errores()['evidenciaArchivoId'] ?? errorEvidencia(); as e) {
              <p class="error-campo" role="alert">{{ e }}</p>
            }
          </div>
        }
        @if (medio() === 'presencial' && modoEvidencia() === 'firma') {
          @if (errores()['evidenciaArchivoId']; as e) {
            <p class="error-campo" role="alert">{{ e }}</p>
          }
        }

        <div class="campo-nativo">
          <label for="observaciones-autorizacion">
            {{ medio() === 'telefono' ? 'Nota de lo conversado' : 'Observaciones (opcional)' }}
          </label>
          <textarea
            id="observaciones-autorizacion"
            data-observaciones
            [maxLength]="largoObservaciones"
            [value]="observaciones()"
            (input)="observaciones.set($any($event.target).value)"
          ></textarea>
          @if (errores()['observaciones'] ?? errorObservaciones(); as e) {
            <p class="error-campo" role="alert">{{ e }}</p>
          }
        </div>

        @if (corrige()) {
          <div class="campo-nativo">
            <label for="motivo-correccion">Motivo de la corrección</label>
            <textarea
              id="motivo-correccion"
              data-motivo-correccion
              [maxLength]="largoMotivo"
              [value]="motivo()"
              (input)="motivo.set($any($event.target).value)"
            ></textarea>
            @if (errores()['motivoCorreccion'] ?? errorMotivo(); as e) {
              <p class="error-campo" role="alert">{{ e }}</p>
            }
          </div>
        }

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error-autorizacion>{{ e }}</ui-aviso>
        }
        @if (envio.porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            {{ mensajePorConfirmar }}
            <button
              uiBoton
              type="button"
              data-repetir-envio
              [disabled]="envio.sinServidor()"
              (click)="envio.reintentar()"
            >
              Repetir envío
            </button>
          </ui-aviso>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            class="grande"
            data-registrar
            [disabled]="!listo() || envio.sinServidor()"
            (click)="registrar()"
          >
            Registrar la decisión del cliente
          </button>
          <button
            uiBoton
            type="button"
            class="grande"
            data-cancelar-autorizacion
            [disabled]="envio.ocupado()"
            (click)="hecho.emit()"
          >
            {{ obsoleta() ? 'Volver al presupuesto' : 'Cancelar' }}
          </button>
        </div>
      }
      @if (lienzoAbierto()) {
        <app-taller-firma (firmada)="alFirmar($event)" (cancelar)="lienzoAbierto.set(false)" />
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AutorizacionDelCliente implements OnInit {
  readonly orden = input.required<OrdenDetalle>();
  readonly presupuesto = input.required<Presupuesto>();
  readonly corrige = input<Autorizacion | null>(null);
  readonly cambiada = output<number | null>();
  readonly hecho = output<void>();

  private readonly entradaEvidencia = viewChild<ElementRef<HTMLInputElement>>('entradaEvidencia');
  private readonly api = inject(PresupuestoServicio);
  private readonly archivos = inject(ArchivosServicio);

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly medios = MEDIOS;
  protected readonly evidencias = EVIDENCIAS;
  protected readonly largoObservaciones = LARGO_DE_OBSERVACIONES;
  protected readonly largoMotivo = LARGO_DE_MOTIVO_DE_CORRECCION;
  protected readonly estado = estadoLegible;
  protected readonly fecha = fechaHora;

  private readonly decisiones = signal<Readonly<Record<string, Decision>>>({});
  protected readonly calculo = signal<CalculoDeVersion | null>(null);
  protected readonly calculando = signal(false);
  protected readonly errorCalculo = signal<string | null>(null);
  protected readonly autorizo = signal('');
  protected readonly medio = signal<Medio | null>(null);
  protected readonly modoEvidencia = signal<Evidencia | null>('firma');
  protected readonly observaciones = signal('');
  protected readonly motivo = signal('');
  protected readonly firma = signal<File | null>(null);
  protected readonly archivo = signal<File | null>(null);
  protected readonly lienzoAbierto = signal(false);
  protected readonly errorEvidencia = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  protected readonly intentado = signal(false);
  protected readonly subiendo = signal(false);
  /** La versión dejó de servir (otra la reemplazó o venció): no se vuelve a enviar. */
  protected readonly obsoleta = signal(false);
  protected readonly registrada = signal<AutorizacionRegistrada | null>(null);

  private readonly autorizacionId = uuidV7();
  private subido: { archivo: File; id: string; clave: string } | null = null;
  private vuelta = 0;

  protected readonly autorizadas = computed(() => this.elegidas('autorizada'));
  protected readonly bloqueada = computed(
    () => this.envio.ocupado() || this.subiendo() || this.obsoleta(),
  );
  /** El total del servidor solo vale si es el de la elección actual. */
  protected readonly totalVigente = computed(() => {
    const c = this.calculo();
    const pedidas = this.autorizadas();
    return c && c.lineas.length === pedidas.length && pedidas.every((l) => c.lineas.includes(l))
      ? c
      : null;
  });
  private readonly todasDecididas = computed(() =>
    this.presupuesto().lineas.every((l) => !!this.decisiones()[l.id]),
  );
  protected readonly errorNombre = computed(() => {
    const n = this.autorizo().trim().length;
    return this.intentado() && (n < 3 || n > 200)
      ? 'Escriba el nombre de quien autoriza (de 3 a 200 caracteres).'
      : null;
  });
  protected readonly errorObservaciones = computed(() =>
    this.intentado() && this.medio() === 'telefono' && !this.observaciones().trim()
      ? 'Anote lo conversado por teléfono.'
      : null,
  );
  protected readonly errorMotivo = computed(() =>
    this.intentado() && this.corrige() && !this.motivo().trim()
      ? 'Escriba por qué se corrige.'
      : null,
  );
  protected readonly listo = computed(
    () =>
      !this.bloqueada() &&
      this.todasDecididas() &&
      (this.autorizadas().length === 0 || !!this.totalVigente()) &&
      this.medio() !== null &&
      (this.medio() !== 'mensaje' || !!this.archivo()),
  );

  ngOnInit(): void {
    const previa = this.corrige();
    if (!previa) return;
    this.decisiones.set(Object.fromEntries(previa.lineas.map((l) => [l.lineaId, l.decision])));
    this.autorizo.set(previa.autorizoNombre);
    void this.calcular();
  }

  private elegidas(d: Decision): string[] {
    return this.presupuesto()
      .lineas.filter((l) => this.decisiones()[l.id] === d)
      .map((l) => l.id);
  }
  protected decision(id: string): Decision | undefined {
    return this.decisiones()[id];
  }
  protected importe(n: number): string {
    return formatearImporte(n, this.presupuesto().moneda);
  }
  protected descripcionDe(id: string): string {
    return this.presupuesto().lineas.find((l) => l.id === id)?.descripcion ?? 'Línea';
  }

  protected decidir(id: string, d: Decision): void {
    this.decisiones.update((x) => ({ ...x, [id]: d }));
    // Lo firmado y lo adjuntado respaldaban otra elección.
    this.firma.set(null);
    this.archivo.set(null);
    const entrada = this.entradaEvidencia()?.nativeElement;
    if (entrada) entrada.value = '';
    void this.calcular();
  }

  protected async calcular(): Promise<void> {
    const mia = ++this.vuelta;
    this.errorCalculo.set(null);
    const lineas = this.autorizadas();
    if (!lineas.length) {
      this.calculo.set(null);
      this.calculando.set(false);
      return;
    }
    this.calculando.set(true);
    const r = await this.api.calcular(this.orden().id, this.presupuesto().version, lineas);
    if (mia !== this.vuelta) return;
    this.calculando.set(false);
    if (r.ok) this.calculo.set(r.valor);
    else this.errorCalculo.set(r.error.mensaje);
  }

  protected elegirMedio(m: Medio | null): void {
    if (m === this.medio()) return;
    this.medio.set(m);
    // La hoja firmada no es la captura de un mensaje: cada medio pide su propio archivo.
    this.archivo.set(null);
  }

  protected alFirmar(f: File): void {
    this.firma.set(f);
    this.lienzoAbierto.set(false);
  }

  protected alElegirArchivo(e: Event): void {
    const f = (e.target as HTMLInputElement).files?.[0] ?? null;
    this.archivo.set(null);
    this.errorEvidencia.set(null);
    if (!f) return;
    const motivo = motivoDeRechazoDeArchivo(f);
    if (motivo) this.errorEvidencia.set(motivo);
    else this.archivo.set(f);
  }

  private archivoElegido(): File | null {
    if (this.medio() === 'telefono') return null;
    if (this.medio() === 'presencial' && this.modoEvidencia() === 'firma') return this.firma();
    return this.archivo();
  }

  protected async registrar(): Promise<void> {
    if (this.envio.sinServidor()) return;
    this.intentado.set(true);
    const medio = this.medio();
    if (
      !medio ||
      !this.listo() ||
      this.errorNombre() ||
      this.errorObservaciones() ||
      this.errorMotivo()
    )
      return;
    this.error.set(null);
    this.errores.set({});
    const evidencia = await this.subirEvidencia(this.archivoElegido());
    if (evidencia === false) return;

    const autorizadas = this.autorizadas();
    const rechazadas = this.elegidas('rechazada');
    const resultado: Resultado = !rechazadas.length
      ? 'total'
      : !autorizadas.length
        ? 'rechazo'
        : 'parcial';
    const previa = this.corrige();
    const observaciones = this.observaciones().trim();
    const p = this.presupuesto();
    const cuerpo = {
      autorizacionId: this.autorizacionId,
      presupuestoVersion: p.version,
      presupuestoHuella: p.huella ?? '',
      resultado,
      lineasAutorizadas: autorizadas,
      lineasRechazadas: rechazadas,
      autorizo: this.autorizo().trim(),
      medio,
      ...(evidencia ? { evidenciaArchivoId: evidencia } : {}),
      ...(observaciones ? { observaciones } : {}),
      ...(previa ? { corrigeId: previa.id, motivoCorreccion: this.motivo().trim() } : {}),
      version: this.orden().version,
    };
    const ordenId = this.orden().id;
    await this.envio.enviar(
      (k) => this.api.autorizar(ordenId, cuerpo, k),
      (r) => {
        if (r.ok) {
          this.registrada.set(r.valor);
          this.cambiada.emit(r.valor.version);
          return;
        }
        this.tratarError(r.error);
      },
    );
  }

  private tratarError(e: {
    clase: string;
    codigo?: string;
    mensaje: string;
    cuerpo?: Readonly<Record<string, unknown>>;
  }): void {
    this.error.set(e.mensaje);
    const detalle = e.cuerpo?.['detalle'];
    if (Array.isArray(detalle))
      this.errores.set(
        Object.fromEntries(
          (detalle as { campo: string; mensaje: string }[]).map((d) => [d.campo, d.mensaje]),
        ),
      );
    if (
      e.codigo === 'tal.presupuesto.version_no_vigente' ||
      e.codigo === 'tal.presupuesto.vencido'
    ) {
      const vigente = e.cuerpo?.['versionVigente'];
      if (typeof vigente === 'number') this.error.set(`${e.mensaje} La vigente es la ${vigente}.`);
      this.obsoleta.set(true);
    }
    if (esConflicto(e)) this.cambiada.emit(null);
  }

  /** El identificador del archivo subido, `null` si no hay evidencia o `false` si no se pudo subir. */
  private async subirEvidencia(f: File | null): Promise<string | null | false> {
    if (!f) return null;
    if (this.subido?.archivo !== f) this.subido = { archivo: f, id: '', clave: claveNueva() };
    const actual = this.subido;
    if (actual.id) return actual.id;
    this.subiendo.set(true);
    const s = await this.archivos.subir(
      f,
      ENTIDAD_EVIDENCIA_DE_AUTORIZACION,
      this.orden().id,
      actual.clave,
    );
    this.subiendo.set(false);
    if (!s.ok) {
      this.error.set(s.error.mensaje);
      return false;
    }
    actual.id = s.valor.id;
    return actual.id;
  }
}
