import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { SesionServicio, personaDeLaSesion } from '@nucleo/sesion/sesion.servicio';
import {
  TallerServicio,
  type ListaDeVerificacion,
  type OrdenDetalle,
  type PuntoDeLista,
} from '@nucleo/taller';
import { Aviso, Boton, Insignia, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { ActividadesServicio } from './actividades.servicio';
import type { Actividad, Referencia } from './actividades.tipos';
import { CalidadServicio } from './calidad.servicio';
import {
  ENTIDAD_FOTOS_TERMINADO,
  type ControlDeCalidad,
  type ResultadoDeCalidad,
  type ResultadoDePrueba,
  type RondaDeCalidad,
} from './calidad.tipos';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { estadoLegible, fechaHora } from './etiquetas';
import { FotosDeIngreso } from './fotos';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { LineaDeOrden } from './surtido.tipos';

interface PruebaCapturada {
  readonly id: number;
  readonly descripcion: string;
  readonly resultado: ResultadoDePrueba | null;
  readonly medicion: string;
  readonly nota: string;
}
interface RetrabajoCapturado {
  /** Se genera al agregar el renglón: la misma captura lo repite. */
  readonly actividadId: string;
  readonly descripcion: string;
  readonly tecnicoId: string;
  readonly lineaId: string;
}
interface Contestado {
  readonly respuesta: string;
  readonly nota: string;
}

const SI_NO: readonly OpcionSegmentada[] = [
  { valor: 'si', etiqueta: 'Sí' },
  { valor: 'no', etiqueta: 'No' },
];
const BIEN_MAL: readonly OpcionSegmentada[] = [
  { valor: 'bien', etiqueta: 'Bien' },
  { valor: 'regular', etiqueta: 'Regular' },
  { valor: 'mal', etiqueta: 'Mal' },
];
const DE_PRUEBA: readonly OpcionSegmentada<ResultadoDePrueba>[] = [
  { valor: 'correcta', etiqueta: 'Correcta' },
  { valor: 'incorrecta', etiqueta: 'Incorrecta' },
  { valor: 'noAplica', etiqueta: 'No aplica' },
];
const SIN_CONTESTAR: Contestado = { respuesta: '', nota: '' };

/**
 * Control de calidad de la orden (SPEC-TAL-004 §6.1 punto 4; IT-568 A). La lista vigente, pruebas, fotografías, las
 * rondas anteriores y dos botones separados: «Pasa» y «Regresar a trabajo». El control va completo en un envío y lo
 * capturado se conserva si algo falla. Quién puede revisar (BR-TAL-018) lo decide el servidor: aquí solo se avisa.
 */
@Component({
  selector: 'app-taller-calidad',
  imports: [Aviso, Boton, FotosDeIngreso, Insignia, Segmentado],
  template: `
    <section class="tarjeta" aria-labelledby="titulo-calidad">
      <header class="encabezado">
        <h3 id="titulo-calidad">Control de calidad</h3>
        <button
          uiBoton
          type="button"
          data-cerrar-calidad
          [disabled]="envio.ocupado()"
          (click)="intentarCerrar()"
        >
          Cerrar revisión
        </button>
      </header>
      @if (trabajo()) {
        <ui-aviso tono="advertencia" data-trabajo-propio>
          Usted trabajó en esta orden. Si la revisión independiente está activa, la revisión la debe
          registrar otra persona.
        </ui-aviso>
      }
      @if (errorCarga(); as e) {
        <ui-aviso tono="peligro" data-error-carga>
          {{ e }}
          <button uiBoton type="button" data-reintentar-carga (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" data-hecho>{{ h }}</ui-aviso>
      }
      @if (errorEnvio(); as e) {
        <ui-aviso tono="peligro" data-error-envio>
          {{ e }}
          @if (detalles().length) {
            <ul>
              @for (d of detalles(); track $index) {
                <li>{{ d }}</li>
              }
            </ul>
          }
        </ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ porConfirmar }}
          <button
            uiBoton
            type="button"
            data-repetir
            [disabled]="envio.sinServidor() || envio.enviando()"
            (click)="envio.reintentar()"
          >
            Repetir el mismo envío
          </button>
        </ui-aviso>
      }
      @if (cargando()) {
        <p data-cargando>Cargando el control de calidad…</p>
      } @else if (puedeRevisar() && !errorCarga()) {
        <form class="paso" novalidate (submit)="$event.preventDefault()">
          @if (puntos().length) {
            <h4>{{ lista()!.nombre }}</h4>
            <ul class="lista tarjetas">
              @for (p of puntos(); track p.id) {
                <li class="tarjeta" [attr.data-punto]="p.id">
                  <p>{{ p.texto }}{{ p.obligatorio ? ' (obligatorio)' : '' }}</p>
                  @if (p.tipoRespuesta === 'texto') {
                    <label class="campo-nativo">
                      <span>Respuesta de «{{ p.texto }}»</span>
                      <input
                        type="text"
                        [value]="contestado(p.id!).respuesta"
                        (input)="contestar(p.id!, { respuesta: valor($event) })"
                      />
                    </label>
                  } @else {
                    <ui-segmentado
                      [etiqueta]="p.texto"
                      [opciones]="opciones(p)"
                      [valor]="contestado(p.id!).respuesta || null"
                      (valorChange)="contestar(p.id!, { respuesta: $event ?? '' })"
                    />
                  }
                  <label class="campo-nativo">
                    <span>Nota de «{{ p.texto }}»</span>
                    <input
                      type="text"
                      maxlength="500"
                      data-nota-punto
                      [value]="contestado(p.id!).nota"
                      (input)="contestar(p.id!, { nota: valor($event) })"
                    />
                  </label>
                  @if (errores()[p.id!]; as e) {
                    <p class="error-campo" role="alert">{{ e }}</p>
                  }
                </li>
              }
            </ul>
          } @else {
            <p data-sin-lista>
              No hay lista de calidad vigente: registre al menos una prueba o una observación.
            </p>
          }

          <h4>Pruebas</h4>
          <ul class="lista tarjetas">
            @for (p of pruebas(); track p.id; let i = $index) {
              <li class="tarjeta" data-prueba>
                <label class="campo-nativo">
                  <span>Prueba {{ i + 1 }}: qué se probó</span>
                  <input
                    type="text"
                    maxlength="300"
                    data-descripcion-prueba
                    [value]="p.descripcion"
                    (input)="cambiarPrueba(p.id, { descripcion: valor($event) })"
                  />
                </label>
                <ui-segmentado
                  [etiqueta]="'Resultado de la prueba ' + (i + 1)"
                  [opciones]="dePrueba"
                  [valor]="p.resultado"
                  (valorChange)="cambiarPrueba(p.id, { resultado: $event })"
                />
                <label class="campo-nativo">
                  <span>Medición (opcional)</span>
                  <input
                    type="text"
                    maxlength="100"
                    data-medicion
                    [value]="p.medicion"
                    (input)="cambiarPrueba(p.id, { medicion: valor($event) })"
                  />
                </label>
                <label class="campo-nativo">
                  <span>Nota de la prueba (opcional)</span>
                  <input
                    type="text"
                    maxlength="500"
                    data-nota-prueba
                    [value]="p.nota"
                    (input)="cambiarPrueba(p.id, { nota: valor($event) })"
                  />
                </label>
                @if (errores()['prueba-' + p.id]; as e) {
                  <p class="error-campo" role="alert">{{ e }}</p>
                }
                <button uiBoton type="button" data-quitar-prueba (click)="quitarPrueba(p.id)">
                  Quitar prueba {{ i + 1 }}
                </button>
              </li>
            }
          </ul>
          <button uiBoton type="button" data-agregar-prueba (click)="agregarPrueba()">
            Agregar prueba
          </button>

          <label class="campo-nativo">
            <span>Observaciones (opcional)</span>
            <textarea
              maxlength="4000"
              data-observaciones
              [value]="observaciones()"
              (input)="observaciones.set(valor($event))"
            ></textarea>
          </label>

          @if (regresando()) {
            <fieldset class="paso" data-regreso>
              <legend>Regresar a trabajo</legend>
              <label class="campo-nativo">
                <span>Motivo</span>
                <input
                  type="text"
                  maxlength="300"
                  data-motivo
                  [value]="motivo()"
                  (input)="motivo.set(valor($event))"
                />
              </label>
              @if (errores()['motivo']; as e) {
                <p class="error-campo" role="alert">{{ e }}</p>
              }
              @if (!tecnicos().length) {
                <p data-sin-tecnicos>
                  La orden no tiene técnicos asignados. Asigne uno antes de regresarla a trabajo.
                </p>
              }
              <ul class="lista tarjetas">
                @for (r of retrabajos(); track r.actividadId; let i = $index) {
                  <li class="tarjeta" data-retrabajo>
                    <label class="campo-nativo">
                      <span>Retrabajo {{ i + 1 }}: qué hay que corregir</span>
                      <input
                        type="text"
                        maxlength="300"
                        data-descripcion-retrabajo
                        [value]="r.descripcion"
                        (input)="cambiarRetrabajo(r.actividadId, { descripcion: valor($event) })"
                      />
                    </label>
                    <label class="campo-nativo">
                      <span>Técnico del retrabajo {{ i + 1 }}</span>
                      <select
                        data-tecnico
                        (change)="cambiarRetrabajo(r.actividadId, { tecnicoId: valor($event) })"
                      >
                        <option value="" [selected]="!r.tecnicoId">Elija un técnico</option>
                        @for (t of tecnicos(); track t.id) {
                          <option [value]="t.id" [selected]="t.id === r.tecnicoId">
                            {{ t.nombre }}
                          </option>
                        }
                      </select>
                    </label>
                    @if (lineas().length) {
                      <label class="campo-nativo">
                        <span>Trabajo del presupuesto (opcional)</span>
                        <select
                          data-linea
                          (change)="cambiarRetrabajo(r.actividadId, { lineaId: valor($event) })"
                        >
                          <option value="" [selected]="!r.lineaId">Sin línea</option>
                          @for (l of lineas(); track l.lineaId) {
                            <option [value]="l.lineaId" [selected]="l.lineaId === r.lineaId">
                              {{ l.descripcion }}
                            </option>
                          }
                        </select>
                      </label>
                    }
                    @if (errores()['retrabajo-' + r.actividadId]; as e) {
                      <p class="error-campo" role="alert">{{ e }}</p>
                    }
                    <button
                      uiBoton
                      type="button"
                      data-quitar-retrabajo
                      (click)="quitarRetrabajo(r.actividadId)"
                    >
                      Quitar retrabajo {{ i + 1 }}
                    </button>
                  </li>
                }
              </ul>
              @if (errores()['retrabajos']; as e) {
                <p class="error-campo" role="alert">{{ e }}</p>
              }
              <button uiBoton type="button" data-agregar-retrabajo (click)="agregarRetrabajo()">
                Agregar retrabajo
              </button>
              <button
                uiBoton
                class="grande"
                type="button"
                data-confirmar-regreso
                [disabled]="envio.bloqueado()"
                (click)="enviar('noPasa')"
              >
                Confirmar regreso a trabajo
              </button>
            </fieldset>
          }

          <div class="acciones" role="group" aria-label="Resultado de la revisión">
            @if (yaPaso()) {
              <p data-ya-paso>La última ronda ya pasó: solo se puede regresar a trabajo.</p>
            } @else {
              <button
                uiBoton
                class="grande"
                type="button"
                data-pasa
                [disabled]="envio.bloqueado()"
                (click)="enviar('pasa')"
              >
                Pasa
              </button>
            }
            <button
              uiBoton
              class="grande"
              type="button"
              data-regresar
              [attr.aria-expanded]="regresando()"
              [disabled]="envio.ocupado()"
              (click)="alternarRegreso()"
            >
              Regresar a trabajo
            </button>
          </div>
        </form>
      }
      @if (puedeRevisar() || sinSubir() > 0) {
        <app-taller-fotos
          [ordenId]="orden().id"
          [entidad]="entidadDeFotos"
          titulo="Fotografías del control de calidad"
          (sinSubir)="sinSubir.set($event)"
        />
      }

      @if (rondas().length) {
        <h4>Rondas anteriores</h4>
        <ol class="lista tarjetas" aria-label="Rondas anteriores">
          @for (r of rondas(); track r.controlId) {
            <li class="tarjeta" data-ronda>
              <p>
                <strong>Ronda {{ r.ronda }}</strong>
                <ui-insignia
                  [tono]="r.resultado === 'pasa' ? 'correcto' : 'advertencia'"
                  [texto]="r.resultado === 'pasa' ? 'Pasa' : 'Regresó a trabajo'"
                />
                {{ r.reviso.nombre }} · {{ fecha(r.momento) }}
              </p>
              @if (r.motivo) {
                <p>Motivo: {{ r.motivo }}</p>
              }
              @for (x of r.respuestas; track x.puntoId) {
                <p>{{ x.texto }}: {{ x.respuesta ?? 'Sin respuesta' }}{{ nota(x.nota) }}</p>
              }
              @for (x of r.pruebas; track x.numero) {
                <p>
                  Prueba «{{ x.descripcion }}»: {{ estado(x.resultado) }} {{ x.medicion ?? ''
                  }}{{ nota(x.nota ?? null) }}
                </p>
              }
              @if (r.observaciones) {
                <p>Observaciones: {{ r.observaciones }}</p>
              }
              @for (x of r.retrabajos; track x.actividadId) {
                <p>
                  Retrabajo: {{ x.descripcion }} · {{ x.tecnico.nombre }} · {{ estado(x.estado) }}
                </p>
              }
            </li>
          }
        </ol>
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CalidadDeLaOrden implements OnInit {
  readonly orden = input.required<OrdenDetalle>();
  /** La orden cambió: la versión nueva, o `null` para volver a leerla. */
  readonly cambiada = output<number | null>();
  readonly cerrar = output<void>();

  private readonly api = inject(CalidadServicio);
  private readonly taller = inject(TallerServicio);
  private readonly actividades = inject(ActividadesServicio);
  private readonly surtido = inject(SurtidoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly control = new IdDeCaptura();
  private readonly superposicion = inject(SuperposicionServicio);

  readonly envio = new EnvioDeOrden();
  readonly sinSubir = signal(0);
  protected readonly entidadDeFotos = ENTIDAD_FOTOS_TERMINADO;
  protected readonly porConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly dePrueba = DE_PRUEBA;
  protected readonly fecha = fechaHora;
  protected readonly estado = estadoLegible;

  protected readonly cargando = signal(true);
  protected readonly errorCarga = signal<string | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly detalles = signal<readonly string[]>([]);
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  protected readonly hecho = signal<string | null>(null);
  protected readonly rondas = signal<readonly RondaDeCalidad[]>([]);
  protected readonly lista = signal<ListaDeVerificacion | null>(null);
  protected readonly tecnicos = signal<readonly Referencia[]>([]);
  protected readonly lineas = signal<readonly LineaDeOrden[]>([]);
  protected readonly trabajo = signal(false);

  private readonly respuestas = signal<Readonly<Record<string, Contestado>>>({});
  protected readonly pruebas = signal<readonly PruebaCapturada[]>([]);
  protected readonly observaciones = signal('');
  protected readonly regresando = signal(false);
  protected readonly motivo = signal('');
  protected readonly retrabajos = signal<readonly RetrabajoCapturado[]>([]);
  private siguiente = 1;

  protected readonly puedeRevisar = computed(() =>
    this.orden().acciones.includes('registrarCalidad'),
  );
  protected readonly yaPaso = computed(() => this.rondas().at(-1)?.resultado === 'pasa');
  protected readonly puntos = computed(() =>
    [...(this.lista()?.puntos ?? [])]
      .filter((p) => p.activo !== false && p.id)
      .sort((a, b) => (a.numero ?? 0) - (b.numero ?? 0)),
  );

  ngOnInit(): void {
    void this.cargar();
  }

  /** Lo que hace falta para revisar. Las rondas se releen aparte después de cada envío. */
  protected async cargar(): Promise<void> {
    const id = this.orden().id;
    this.cargando.set(true);
    this.errorCarga.set(null);
    const [rondas, listas, asignaciones, lineas] = await Promise.all([
      this.api.rondas(id),
      this.taller.listarListas(),
      this.actividades.asignaciones(id),
      this.surtido.lineas(id),
    ]);
    const falla = [rondas, listas, asignaciones, lineas].find((r) => !r.ok);
    if (falla && !falla.ok) this.errorCarga.set(falla.error.mensaje);
    if (rondas.ok) this.rondas.set(rondas.valor.elementos);
    if (listas.ok) this.lista.set(this.vigente(listas.valor.datos));
    if (asignaciones.ok) {
      const vigentes = asignaciones.valor.datos.filter((a) => a.hasta === null);
      this.tecnicos.set([...new Map(vigentes.map((a) => [a.tecnico.id, a.tecnico])).values()]);
    }
    if (lineas.ok) {
      this.lineas.set(
        lineas.valor.elementos.filter(
          (l) => l.tipo === 'manoObra' && (l.estado === 'autorizada' || l.estado === 'realizada'),
        ),
      );
    }
    this.cargando.set(false);
    await this.avisarSiTrabajo(id);
  }

  /** La del tipo de unidad o, si no hay, la general: la misma regla que aplica el servidor. */
  private vigente(listas: readonly ListaDeVerificacion[]): ListaDeVerificacion | null {
    const tipo = this.orden().unidad.tipoUnidadId;
    const activas = listas
      .filter((l) => l.momento === 'calidad' && l.activa)
      .sort((a, b) => a.id.localeCompare(b.id));
    return (
      activas.find((l) => l.tipoUnidadId !== null && l.tipoUnidadId === tipo) ??
      activas.find((l) => l.tipoUnidadId === null) ??
      null
    );
  }

  /** Solo un aviso al entrar: quien decide es el servidor (422 `BR-TAL-018`). Una falla aquí no estorba. */
  private async avisarSiTrabajo(ordenId: string): Promise<void> {
    const persona = personaDeLaSesion();
    if (!persona || !tienePermiso(this.sesion.permisos(), PERMISOS_TAL.configurar)) return;
    const [tecnicos, actividades] = await Promise.all([
      this.actividades.tecnicos(),
      this.actividades.actividades(ordenId),
    ]);
    if (!tecnicos.ok || !actividades.ok) return;
    const mio = tecnicos.valor.datos.find((t) => t.usuario.id === persona.usuarioId)?.id;
    this.trabajo.set(
      actividades.valor.elementos.some(
        (a: Actividad & { readonly tramos?: readonly unknown[] }) =>
          a.tecnico.id === mio &&
          (a.clase === 'trabajo' || a.clase === 'retrabajo') &&
          (a.tramos?.length ?? 0) > 0,
      ),
    );
  }

  /** Cerrar descarta lo capturado: con algo capturado o fotos sin subir, pide confirmar antes (FR-TAL-048). */
  protected async intentarCerrar(): Promise<void> {
    if (!this.hayCapturaSinSubir()) {
      this.cerrar.emit();
      return;
    }
    const seguir = await confirmar(this.superposicion, {
      titulo: 'Cerrar la revisión',
      mensaje:
        'Hay respuestas, pruebas, retrabajos, observaciones o fotografías capturados o sin subir. Si cierra, se descartan.',
      textoConfirmar: 'Cerrar y descartar',
      destructiva: true,
    });
    if (seguir) this.cerrar.emit();
  }

  private hayCapturaSinSubir(): boolean {
    return (
      this.sinSubir() > 0 ||
      Object.values(this.respuestas()).some(
        (c) => c.respuesta.trim() !== '' || c.nota.trim() !== '',
      ) ||
      this.pruebas().length > 0 ||
      this.retrabajos().length > 0 ||
      this.observaciones().trim() !== '' ||
      this.motivo().trim() !== ''
    );
  }

  protected valor(e: Event): string {
    return (e.target as HTMLInputElement).value;
  }
  protected opciones(p: PuntoDeLista): readonly OpcionSegmentada[] {
    return p.tipoRespuesta === 'si_no' ? SI_NO : BIEN_MAL;
  }
  protected nota(n: string | null): string {
    return n ? ` (${n})` : '';
  }
  protected contestado(puntoId: string): Contestado {
    return this.respuestas()[puntoId] ?? SIN_CONTESTAR;
  }
  protected contestar(puntoId: string, cambio: Partial<Contestado>): void {
    this.respuestas.update((r) => ({
      ...r,
      [puntoId]: { ...this.contestado(puntoId), ...cambio },
    }));
  }
  protected agregarPrueba(): void {
    this.pruebas.update((l) => [
      ...l,
      { id: this.siguiente++, descripcion: '', resultado: null, medicion: '', nota: '' },
    ]);
  }
  protected cambiarPrueba(id: number, cambio: Partial<PruebaCapturada>): void {
    this.pruebas.update((l) => l.map((p) => (p.id === id ? { ...p, ...cambio } : p)));
  }
  protected quitarPrueba(id: number): void {
    this.pruebas.update((l) => l.filter((p) => p.id !== id));
  }
  protected alternarRegreso(): void {
    this.regresando.update((v) => !v);
    if (this.regresando() && !this.retrabajos().length) this.agregarRetrabajo();
  }
  protected agregarRetrabajo(): void {
    this.retrabajos.update((l) => [
      ...l,
      { actividadId: uuidV7(), descripcion: '', tecnicoId: '', lineaId: '' },
    ]);
  }
  protected cambiarRetrabajo(actividadId: string, cambio: Partial<RetrabajoCapturado>): void {
    this.retrabajos.update((l) =>
      l.map((r) => (r.actividadId === actividadId ? { ...r, ...cambio } : r)),
    );
  }
  protected quitarRetrabajo(actividadId: string): void {
    this.retrabajos.update((l) => l.filter((r) => r.actividadId !== actividadId));
  }

  /** Lo que la pantalla puede señalar en su campo antes de enviar; el resto lo decide el servidor. */
  private revisar(resultado: ResultadoDeCalidad): Record<string, string> {
    const e: Record<string, string> = {};
    for (const p of this.puntos()) {
      const c = this.contestado(p.id!);
      if (p.obligatorio && !c.respuesta.trim()) e[p.id!] = 'El punto es obligatorio.';
      else if ((c.respuesta === 'no' || c.respuesta === 'mal') && !c.nota.trim())
        e[p.id!] = 'Escriba una nota: la respuesta es «no» o «mal».';
    }
    for (const p of this.pruebas()) {
      if (!p.descripcion.trim() || !p.resultado)
        e[`prueba-${p.id}`] = 'Escriba qué se probó y elija el resultado.';
    }
    if (resultado === 'noPasa') {
      if (!this.motivo().trim()) e['motivo'] = 'El motivo es obligatorio.';
      if (!this.retrabajos().length) e['retrabajos'] = 'Agregue al menos un retrabajo.';
      for (const r of this.retrabajos()) {
        if (!r.descripcion.trim() || !r.tecnicoId)
          e[`retrabajo-${r.actividadId}`] = 'Escriba qué corregir y elija el técnico.';
      }
    }
    return e;
  }

  private cuerpo(resultado: ResultadoDeCalidad): Omit<ControlDeCalidad, 'controlId' | 'version'> {
    const texto = (v: string) => v.trim() || undefined;
    const lista = this.lista();
    return {
      resultado,
      ...(lista ? { listaId: lista.id } : {}),
      respuestas: this.puntos().flatMap((p) => {
        const c = this.contestado(p.id!);
        const respuesta = texto(c.respuesta);
        const nota = texto(c.nota);
        return respuesta || nota
          ? [{ puntoId: p.id!, ...(respuesta ? { respuesta } : {}), ...(nota ? { nota } : {}) }]
          : [];
      }),
      pruebas: this.pruebas().map((p) => ({
        descripcion: p.descripcion.trim(),
        resultado: p.resultado!,
        ...(texto(p.medicion) ? { medicion: texto(p.medicion) } : {}),
        ...(texto(p.nota) ? { nota: texto(p.nota) } : {}),
      })),
      ...(resultado === 'noPasa' ? { motivo: this.motivo().trim() } : {}),
      ...(texto(this.observaciones()) ? { observaciones: texto(this.observaciones()) } : {}),
      retrabajos:
        resultado === 'noPasa'
          ? this.retrabajos().map((r) => ({
              actividadId: r.actividadId,
              ...(r.lineaId ? { lineaId: r.lineaId } : {}),
              descripcion: r.descripcion.trim(),
              tecnicoId: r.tecnicoId,
            }))
          : [],
    };
  }

  protected async enviar(resultado: ResultadoDeCalidad): Promise<void> {
    if (this.envio.bloqueado()) return;
    this.hecho.set(null);
    this.errorEnvio.set(null);
    this.detalles.set([]);
    const errores = this.revisar(resultado);
    this.errores.set(errores);
    if (Object.keys(errores).length) {
      this.errorEnvio.set('Revise los campos marcados.');
      return;
    }
    const captura = this.cuerpo(resultado);
    const cuerpo: ControlDeCalidad = {
      controlId: this.control.de(captura),
      ...captura,
      version: this.orden().version,
    };
    const ordenId = this.orden().id;
    await this.envio.enviar(
      (clave) => this.api.registrar(ordenId, cuerpo, clave),
      (r) => this.resolver(r),
    );
  }

  private async resolver(
    r: ResultadoApi<{
      readonly ronda: number;
      readonly resultado: ResultadoDeCalidad;
      readonly version: number;
    }>,
  ): Promise<void> {
    if (r.ok) {
      this.guardado(
        r.valor.resultado === 'pasa'
          ? `Ronda ${r.valor.ronda}: la orden pasó el control de calidad.`
          : `Ronda ${r.valor.ronda}: la orden regresó a trabajo.`,
      );
      this.cambiada.emit(r.valor.version);
    } else if (r.error.codigo === 'tal.calidad.ya_registrada') {
      this.guardado(r.error.mensaje);
      this.cambiada.emit(null);
    } else {
      this.errorEnvio.set(r.error.mensaje);
      this.detalles.set(this.leerDetalle(r.error.cuerpo));
      // Otra persona cambió la orden: se vuelve a leer y lo capturado se queda; nunca se reenvía solo.
      if (!esConflicto(r.error)) return;
      this.cambiada.emit(null);
    }
    const rondas = await this.api.rondas(this.orden().id);
    if (rondas.ok) this.rondas.set(rondas.valor.elementos);
  }

  private guardado(mensaje: string): void {
    this.control.olvidar();
    this.respuestas.set({});
    this.pruebas.set([]);
    this.observaciones.set('');
    this.motivo.set('');
    this.retrabajos.set([]);
    this.regresando.set(false);
    this.hecho.set(mensaje);
  }

  /** `detalle` del 422 (`campo`, `mensaje`), con el texto del punto en lugar de su identificador. */
  private leerDetalle(cuerpo?: Readonly<Record<string, unknown>>): readonly string[] {
    const detalle = cuerpo?.['detalle'];
    if (!Array.isArray(detalle)) return [];
    return (detalle as { campo?: string; mensaje?: string }[]).flatMap((d) => {
      if (!d.mensaje) return [];
      const punto = this.puntos().find((p) => d.campo?.includes(p.id!));
      return [punto ? `${punto.texto}: ${d.mensaje}` : d.mensaje];
    });
  }
}
