import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
  OnInit,
} from '@angular/core';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton, Insignia } from '@ui';
import { ActividadesServicio } from './actividades.servicio';
import type {
  Actividad,
  Asignacion as AsignacionLeida,
  Bahia,
  Papel,
  Tecnico,
} from './actividades.tipos';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { ACTIVIDAD_TEXTO, PAPEL_TEXTO, fechaHora } from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { LineaDeOrden } from './surtido.tipos';

/** «2026-12-06T18:00:00Z» → «2026-12-06» en la hora local, para el campo de fecha. */
const diaLocal = (iso: string | null): string => {
  if (!iso) return '';
  const d = new Date(iso);
  const dos = (n: number) => String(n).padStart(2, '0');
  return isNaN(d.getTime())
    ? ''
    : `${d.getFullYear()}-${dos(d.getMonth() + 1)}-${dos(d.getDate())}`;
};

/**
 * Asignación de la orden (SPEC-TAL-003 §6.1 punto 11; OC-25): técnico, bahía y fecha prometida, con avisos de bahía
 * ocupada o de tipo no admitido que no impiden guardar, y la propuesta de actividades por línea de mano de obra.
 */
@Component({
  selector: 'app-taller-asignacion',
  imports: [Aviso, Boton, Insignia],
  template: `
    <section class="tarjeta" aria-labelledby="titulo-asignacion" data-asignacion>
      <header class="encabezado">
        <h3 id="titulo-asignacion">Asignación</h3>
        <!-- Con un envío sin respuesta no se cierra: se perderían su clave y su identificador. -->
        <button
          uiBoton
          type="button"
          data-cerrar-asignacion
          [disabled]="envio.ocupado()"
          (click)="cerrar.emit()"
        >
          Cerrar
        </button>
      </header>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (errorEnvio(); as e) {
        <ui-aviso tono="peligro" data-error-envio>{{ e }}</ui-aviso>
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
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" data-hecho>{{ h }}</ui-aviso>
      }
      @for (a of avisosDelServidor(); track a.codigo) {
        <ui-aviso tono="advertencia" data-advertencia>{{ a.mensaje }}</ui-aviso>
      }

      @if (asignaciones(); as lista) {
        <ul class="lista" aria-label="Asignaciones vigentes">
          @for (a of vigentes(); track a.id) {
            <li [attr.data-vigente]="a.papel">
              {{ papelDe(a.papel) }}: {{ a.tecnico.nombre }}
              @if (a.bahiaId) {
                · {{ bahiaDe(a.bahiaId) }}
              }
              · desde {{ fecha(a.desde) }}
              @if (a.papel === 'apoyo') {
                <button
                  uiBoton
                  type="button"
                  data-retirar
                  [disabled]="envio.ocupado()"
                  (click)="retirando.set(a.id); motivoRetiro.set('')"
                >
                  Retirar
                </button>
              }
            </li>
          } @empty {
            <li>Todavía no hay técnicos asignados.</li>
          }
        </ul>
        @if (retirando(); as id) {
          <form class="paso" (submit)="retirar($event, id)">
            <div class="campo-nativo">
              <label for="motivo-retiro">Por qué se retira</label>
              <input
                id="motivo-retiro"
                data-motivo-retiro
                maxlength="300"
                [value]="motivoRetiro()"
                (input)="motivoRetiro.set($any($event.target).value)"
              />
            </div>
            <button uiBoton type="submit" data-confirmar-retiro [disabled]="envio.bloqueado()">
              Retirar apoyo
            </button>
          </form>
        }

        <form class="paso" data-formulario-asignacion (submit)="guardar($event)">
          <div class="rejilla">
            <div class="campo-nativo">
              <label for="asig-papel">Papel</label>
              <select id="asig-papel" data-papel (change)="papel.set($any($event.target).value)">
                @for (p of papeles; track p) {
                  <option [value]="p" [selected]="papel() === p">{{ papelDe(p) }}</option>
                }
              </select>
            </div>
            <div class="campo-nativo">
              <label for="asig-tecnico">Técnico</label>
              <select
                id="asig-tecnico"
                data-tecnico
                (change)="tecnicoId.set($any($event.target).value)"
              >
                <option value="" [selected]="!tecnicoId()">Elija</option>
                @for (t of tecnicos(); track t.id) {
                  <option [value]="t.id" [selected]="tecnicoId() === t.id">
                    {{ t.usuario.nombre }}
                  </option>
                }
              </select>
            </div>
            <div class="campo-nativo">
              <label for="asig-bahia">Bahía</label>
              <select id="asig-bahia" data-bahia (change)="bahiaId.set($any($event.target).value)">
                <option value="" [selected]="!bahiaId()">Sin bahía</option>
                @for (b of bahias(); track b.id) {
                  <option [value]="b.id" [selected]="bahiaId() === b.id">
                    {{ b.codigo }} · {{ b.nombre }}
                  </option>
                }
              </select>
            </div>
            <div class="campo-nativo">
              <label for="asig-fecha">Fecha prometida</label>
              <input
                id="asig-fecha"
                type="date"
                data-fecha
                [value]="fechaPrometida()"
                (input)="fechaPrometida.set($any($event.target).value)"
              />
            </div>
          </div>
          @for (a of avisosDeBahia(); track a) {
            <ui-aviso tono="advertencia" data-aviso-bahia>{{ a }}</ui-aviso>
          }
          @if (exigeMotivo()) {
            <div class="campo-nativo">
              <label for="asig-motivo">Por qué se cambia</label>
              <input
                id="asig-motivo"
                data-motivo
                maxlength="300"
                [value]="motivo()"
                (input)="motivo.set($any($event.target).value)"
              />
            </div>
          }
          @if (errorCaptura(); as e) {
            <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
          }
          <button
            uiBoton
            type="submit"
            variante="primario"
            class="grande"
            data-guardar
            [disabled]="envio.bloqueado()"
          >
            Guardar asignación
          </button>
        </form>

        @if (puedeActividades()) {
          <h3>Actividades</h3>
          <ul class="lista" aria-label="Actividades de la orden">
            @for (a of actividades(); track a.id) {
              <li [attr.data-actividad]="a.id">
                {{ a.descripcion }} · {{ a.tecnico.nombre }}
                <ui-insignia tono="neutra" [texto]="estadoDe(a.estado)" />
              </li>
            } @empty {
              <li>Todavía no hay actividades.</li>
            }
          </ul>
          @for (l of propuestas(); track l.lineaId) {
            <form class="paso" [attr.data-propuesta]="l.lineaId" (submit)="crear($event, l)">
              <p>Mano de obra sin actividad: {{ l.descripcion }}</p>
              <div class="rejilla">
                <div class="campo-nativo">
                  <label [for]="'tec-' + l.lineaId">Técnico</label>
                  <select
                    [id]="'tec-' + l.lineaId"
                    data-tecnico-actividad
                    (change)="tecnicoDeLinea(l.lineaId, $any($event.target).value)"
                  >
                    <option value="" [selected]="!tecnicoPropuesto(l.lineaId)">Elija</option>
                    @for (t of tecnicos(); track t.id) {
                      <option [value]="t.id" [selected]="tecnicoPropuesto(l.lineaId) === t.id">
                        {{ t.usuario.nombre }}
                      </option>
                    }
                  </select>
                </div>
                <div class="campo-nativo">
                  <label [for]="'min-' + l.lineaId">Tiempo estimado (minutos)</label>
                  <input
                    [id]="'min-' + l.lineaId"
                    data-estimado
                    inputmode="numeric"
                    [value]="estimados()[l.lineaId] ?? ''"
                    (input)="estimar(l.lineaId, $any($event.target).value)"
                  />
                </div>
              </div>
              <button uiBoton type="submit" data-crear-actividad [disabled]="envio.bloqueado()">
                Crear actividad
              </button>
            </form>
          }
          <form class="paso" data-actividad-libre (submit)="crearLibre($event)">
            <div class="rejilla">
              <div class="campo-nativo">
                <label for="libre-clase">Clase de actividad</label>
                <select id="libre-clase" data-clase (change)="clase.set($any($event.target).value)">
                  <option value="diagnostico" [selected]="clase() === 'diagnostico'">
                    Diagnóstico
                  </option>
                  <option value="trabajo" [selected]="clase() === 'trabajo'">Trabajo</option>
                  <option value="retrabajo" [selected]="clase() === 'retrabajo'">Retrabajo</option>
                </select>
              </div>
              <div class="campo-nativo">
                <label for="libre-descripcion">Qué hay que hacer</label>
                <input
                  id="libre-descripcion"
                  data-descripcion
                  maxlength="300"
                  [value]="descripcion()"
                  (input)="descripcion.set($any($event.target).value)"
                />
              </div>
              <div class="campo-nativo">
                <label for="libre-tecnico">Técnico</label>
                <select
                  id="libre-tecnico"
                  data-tecnico-libre
                  (change)="tecnicoLibre.set($any($event.target).value)"
                >
                  <option value="" [selected]="!tecnicoLibre()">Elija</option>
                  @for (t of tecnicos(); track t.id) {
                    <option [value]="t.id" [selected]="tecnicoLibre() === t.id">
                      {{ t.usuario.nombre }}
                    </option>
                  }
                </select>
              </div>
            </div>
            <button uiBoton type="submit" data-crear-libre [disabled]="envio.bloqueado()">
              Agregar actividad
            </button>
          </form>
        }
      } @else if (!error()) {
        <p data-cargando>Cargando la asignación…</p>
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AsignacionDeLaOrden implements OnInit {
  readonly orden = input.required<OrdenDetalle>();
  /** La versión nueva de la orden, o `null` cuando solo hay que volver a leerla. */
  readonly cambiada = output<number | null>();
  readonly cerrar = output<void>();

  private readonly api = inject(ActividadesServicio);
  private readonly surtido = inject(SurtidoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly idDeAsignacion = new IdDeCaptura();
  private readonly idsDeActividad = new Map<string, IdDeCaptura>();

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly papeles: readonly Papel[] = ['diagnostico', 'responsable', 'apoyo'];
  protected readonly papelDe = (p: string) => PAPEL_TEXTO[p] ?? p;
  protected readonly estadoDe = (e: string) => ACTIVIDAD_TEXTO[e] ?? e;
  protected readonly fecha = fechaHora;

  protected readonly tecnicos = signal<readonly Tecnico[]>([]);
  protected readonly bahias = signal<readonly Bahia[]>([]);
  protected readonly asignaciones = signal<readonly AsignacionLeida[] | null>(null);
  protected readonly actividades = signal<readonly Actividad[]>([]);
  private readonly lineas = signal<readonly LineaDeOrden[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);
  protected readonly avisosDelServidor = signal<
    readonly { readonly codigo: string; readonly mensaje: string }[]
  >([]);

  protected readonly papel = signal<Papel>('responsable');
  protected readonly tecnicoId = signal('');
  protected readonly bahiaId = signal('');
  protected readonly fechaPrometida = signal('');
  protected readonly motivo = signal('');
  protected readonly retirando = signal<string | null>(null);
  protected readonly motivoRetiro = signal('');
  private readonly tecnicosDeLinea = signal<Readonly<Record<string, string>>>({});
  protected readonly estimados = signal<Readonly<Record<string, string>>>({});
  protected readonly clase = signal<'diagnostico' | 'trabajo' | 'retrabajo'>('diagnostico');
  protected readonly descripcion = signal('');
  protected readonly tecnicoLibre = signal('');
  private consulta = 0;

  protected readonly puedeActividades = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.actividad),
  );
  protected readonly vigentes = computed(() => (this.asignaciones() ?? []).filter((a) => !a.hasta));
  private readonly responsable = computed(() =>
    this.vigentes().find((a) => a.papel === 'responsable'),
  );
  protected readonly exigeMotivo = computed(
    () => this.papel() !== 'apoyo' && this.vigentes().some((a) => a.papel === this.papel()),
  );
  /** Avisos que informan y no impiden guardar (BR-TAL-016 es de V1). */
  protected readonly avisosDeBahia = computed(() => {
    const b = this.bahias().find((x) => x.id === this.bahiaId());
    if (!b) return [];
    const avisos: string[] = [];
    const otras = b.ocupadaPor.filter((o) => o.ordenId !== this.orden().id);
    if (otras.length)
      avisos.push(`La bahía está ocupada por la orden ${otras.map((o) => o.folio).join(', ')}.`);
    const tipo = this.orden().unidad.tipoUnidadId;
    if (b.tiposUnidad && tipo && !b.tiposUnidad.includes(tipo))
      avisos.push('La bahía no admite el tipo de unidad de la orden.');
    return avisos;
  });
  /** Líneas de mano de obra autorizadas sin actividad viva: la pantalla propone una por cada una. */
  protected readonly propuestas = computed(() => {
    const conActividad = new Set(
      this.actividades()
        .filter((a) => a.estado !== 'cancelada')
        .map((a) => a.lineaId),
    );
    return this.lineas().filter(
      (l) => l.tipo === 'manoObra' && l.estado === 'autorizada' && !conActividad.has(l.lineaId),
    );
  });

  ngOnInit(): void {
    this.fechaPrometida.set(diaLocal(this.orden().fechaPrometida));
    this.papel.set(this.orden().estado === 'recibida' ? 'diagnostico' : 'responsable');
    void this.cargar();
  }

  protected bahiaDe(id: string): string {
    return this.bahias().find((b) => b.id === id)?.codigo ?? 'Bahía';
  }

  async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.error.set(null);
    const id = this.orden().id;
    const [asignaciones, tecnicos, bahias, actividades, lineas] = await Promise.all([
      this.api.asignaciones(id),
      this.api.tecnicos(true),
      this.api.bahias(true),
      this.puedeActividades() ? this.api.actividades(id) : null,
      this.puedeActividades() ? this.surtido.lineas(id) : null,
    ]);
    if (mia !== this.consulta) return;
    const falla = [asignaciones, tecnicos, bahias, actividades, lineas].find((r) => r && !r.ok);
    if (falla && !falla.ok) this.error.set(falla.error.mensaje);
    if (tecnicos.ok) this.tecnicos.set(tecnicos.valor.datos);
    if (bahias.ok) this.bahias.set(bahias.valor.datos);
    if (actividades?.ok) this.actividades.set(actividades.valor.elementos);
    if (lineas?.ok) this.lineas.set(lineas.valor.elementos);
    if (asignaciones.ok) this.asignaciones.set(asignaciones.valor.datos);
  }

  protected tecnicoPropuesto(lineaId: string): string {
    return this.tecnicosDeLinea()[lineaId] ?? this.responsable()?.tecnico.id ?? '';
  }
  protected tecnicoDeLinea(lineaId: string, id: string): void {
    this.tecnicosDeLinea.update((m) => ({ ...m, [lineaId]: id }));
  }
  protected estimar(lineaId: string, v: string): void {
    this.estimados.update((m) => ({ ...m, [lineaId]: v }));
  }

  private empezar(): void {
    this.errorCaptura.set(null);
    this.errorEnvio.set(null);
    this.hecho.set(null);
    this.avisosDelServidor.set([]);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.envio.ocupado()) return;
    this.empezar();
    const tecnicoId = this.tecnicoId();
    if (!tecnicoId) return this.errorCaptura.set('Elija el técnico.');
    const motivo = this.motivo().trim();
    if (this.exigeMotivo() && !motivo) return this.errorCaptura.set('Escriba por qué se cambia.');
    const dia = this.fechaPrometida();
    const cambiaFecha = !!dia && dia !== diaLocal(this.orden().fechaPrometida);
    const captura = {
      papel: this.papel(),
      tecnicoId,
      ...(this.bahiaId() ? { bahiaId: this.bahiaId() } : {}),
      // Instante ISO a mediodía local del día escrito (el servidor no acepta «AAAA-MM-DD» suelto).
      ...(cambiaFecha ? { fechaPrometida: new Date(`${dia}T12:00:00`).toISOString() } : {}),
      ...(this.exigeMotivo() ? { motivoCambio: motivo } : {}),
      version: this.orden().version,
    };
    const asignacionId = this.idDeAsignacion.de(captura);
    await this.enviar(
      (clave) => this.api.asignar(this.orden().id, { asignacionId, ...captura }, clave),
      async (v) => {
        this.idDeAsignacion.olvidar();
        this.avisosDelServidor.set(v.advertencias);
        this.hecho.set('Asignación guardada.');
        this.tecnicoId.set('');
        this.motivo.set('');
        this.cambiada.emit(v.version);
      },
    );
  }

  protected async retirar(evento: Event, id: string): Promise<void> {
    evento.preventDefault();
    if (this.envio.ocupado()) return;
    this.empezar();
    const motivo = this.motivoRetiro().trim();
    if (!motivo) return this.errorCaptura.set('Escriba por qué se retira.');
    await this.enviar(
      (clave) => this.api.retirar(this.orden().id, id, motivo, clave),
      async () => {
        this.retirando.set(null);
        this.hecho.set('Apoyo retirado.');
        this.cambiada.emit(null);
      },
    );
  }

  protected async crear(evento: Event, l: LineaDeOrden): Promise<void> {
    evento.preventDefault();
    const escrito = (this.estimados()[l.lineaId] ?? '').trim();
    if (escrito && !/^[1-9]\d*$/.test(escrito)) {
      this.empezar();
      return this.errorCaptura.set('El tiempo estimado son minutos enteros mayores que cero.');
    }
    await this.crearActividad(l.lineaId, {
      clase: 'trabajo',
      lineaId: l.lineaId,
      descripcion: l.descripcion.slice(0, 300),
      tecnicoId: this.tecnicoPropuesto(l.lineaId),
      ...(escrito ? { tiempoEstimadoMin: Number(escrito) } : {}),
    });
  }

  protected async crearLibre(evento: Event): Promise<void> {
    evento.preventDefault();
    const descripcion = this.descripcion().trim();
    if (!descripcion) {
      this.empezar();
      return this.errorCaptura.set('Escriba qué hay que hacer.');
    }
    await this.crearActividad(
      'libre',
      { clase: this.clase(), descripcion, tecnicoId: this.tecnicoLibre() },
      () => this.descripcion.set(''),
    );
  }

  private async crearActividad(
    llave: string,
    datos: {
      clase: 'diagnostico' | 'trabajo' | 'retrabajo';
      lineaId?: string;
      descripcion: string;
      tecnicoId: string;
      tiempoEstimadoMin?: number;
    },
    alExito: () => void = () => undefined,
  ): Promise<void> {
    if (this.envio.ocupado()) return;
    this.empezar();
    if (!datos.tecnicoId) return this.errorCaptura.set('Elija el técnico.');
    const ids = this.idsDeActividad.get(llave) ?? new IdDeCaptura();
    this.idsDeActividad.set(llave, ids);
    const actividadId = ids.de(datos);
    await this.enviar(
      (clave) => this.api.crearActividad(this.orden().id, { actividadId, ...datos }, clave),
      async (v) => {
        ids.olvidar();
        alExito();
        this.hecho.set('Actividad creada.');
        this.cambiada.emit(v.version);
      },
    );
  }

  private async enviar<T>(
    llamada: (clave: string) => Promise<ResultadoApi<T>>,
    alExito: (valor: T) => Promise<void>,
  ): Promise<void> {
    await this.envio.enviar(llamada, async (r) => {
      if (r.ok) {
        await alExito(r.valor);
        await this.cargar();
        return;
      }
      this.errorEnvio.set(r.error.mensaje);
      if (esConflicto(r.error)) {
        this.cambiada.emit(null);
        await this.cargar();
      }
    });
  }
}
