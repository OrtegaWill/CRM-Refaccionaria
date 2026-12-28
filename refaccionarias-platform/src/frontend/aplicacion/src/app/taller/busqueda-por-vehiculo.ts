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
import { ENTORNO } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import { moduloAdmitido, tienePermiso } from '@nucleo/sesion/permisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { Aviso, Boton } from '@ui';
import { PERMISOS_AUT } from '../automotriz/permisos';

export interface ParteElegida {
  readonly id: string;
  readonly codigo: string;
  readonly nombre: string;
}

type Parte = ParteElegida;

/**
 * «Buscar por vehículo» del editor de presupuesto (SPEC-TAL-002 §6.1 punto 4; BR-AUT-001): las partes que AUT dice que
 * aplican a la configuración del vehículo de la unidad de la orden. No deduce compatibilidad: la lee. Solo existe si la
 * bandera `aut` está encendida, la PC admite `aut`, la sesión puede leer AUT y la unidad tiene vehículo; en cualquier otro
 * caso no pide nada a `/aut` (o, si el vehículo no existe, calla: 404 = sin opción, no error).
 */
@Component({
  selector: 'app-taller-busqueda-por-vehiculo',
  imports: [Aviso, Boton],
  template: `
    @if (disponible()) {
      <div data-por-vehiculo>
        <button uiBoton type="button" data-por-vehiculo-abrir (click)="alternar()">
          Buscar por vehículo
        </button>
        @if (abierta()) {
          <div class="campo-nativo">
            <label for="buscar-por-vehiculo">Filtrar las partes del vehículo (opcional)</label>
            <input
              id="buscar-por-vehiculo"
              type="search"
              data-por-vehiculo-q
              [value]="q()"
              (input)="q.set($any($event.target).value)"
              (keydown.enter)="cargar($event)"
            />
          </div>
          <button uiBoton type="button" data-por-vehiculo-buscar (click)="cargar()">
            Buscar partes
          </button>
          @if (error(); as e) {
            <ui-aviso tono="peligro">{{ e }}</ui-aviso>
          }
          @if (partes(); as ps) {
            <ul class="lista" aria-label="Partes del vehículo de la unidad">
              @for (p of ps; track p.id) {
                <li>
                  <button
                    uiBoton
                    type="button"
                    [attr.data-por-vehiculo-resultado]="p.id"
                    (click)="elegir(p)"
                  >
                    {{ p.codigo }} · {{ p.nombre }}
                  </button>
                </li>
              } @empty {
                <li>No hay partes para este vehículo con ese filtro.</li>
              }
            </ul>
          }
        }
      </div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BusquedaPorVehiculo implements OnInit {
  readonly unidadId = input.required<string>();
  readonly elegido = output<ParteElegida>();

  private readonly entorno = inject(ENTORNO);
  private readonly sesion = inject(SesionServicio);
  private readonly aut = inject(AutomotrizServicio);

  private readonly configuracionId = signal<string | null>(null);
  protected readonly abierta = signal(false);
  protected readonly q = signal('');
  protected readonly partes = signal<readonly Parte[] | null>(null);
  protected readonly error = signal<string | null>(null);
  private consulta = 0;

  /** Las cuatro guardas, antes de cualquier petición. */
  private readonly permitida = computed(
    () =>
      this.entorno.banderas?.aut === true &&
      moduloAdmitido(this.sesion.modulosDeLaPc(), 'aut') &&
      tienePermiso(this.sesion.permisos(), PERMISOS_AUT.consultar) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_AUT.unidad),
  );
  protected readonly disponible = computed(
    () => this.permitida() && this.configuracionId() !== null,
  );

  async ngOnInit(): Promise<void> {
    if (!this.permitida()) return;
    const r = await this.aut.obtenerVehiculoDeUnidad(this.unidadId());
    if (r.ok && r.valor.configuracionId) this.configuracionId.set(r.valor.configuracionId);
  }

  protected alternar(): void {
    const abrir = !this.abierta();
    this.abierta.set(abrir);
    if (abrir && this.partes() === null) void this.cargar();
  }

  protected async cargar(e?: Event): Promise<void> {
    e?.preventDefault();
    const configuracionId = this.configuracionId();
    if (!configuracionId) return;
    const mia = ++this.consulta;
    this.error.set(null);
    const q = this.q().trim();
    const r = await this.aut.partesDeConfiguracion(configuracionId, {
      pagina: 1,
      tamano: 20,
      ...(q ? { q } : {}),
    });
    if (mia !== this.consulta) return;
    if (r.ok)
      this.partes.set(
        r.valor.datos.map((x) => ({
          id: x.conceptoId,
          codigo: x.codigo,
          nombre: x.nombre,
        })),
      );
    else this.error.set(r.error.mensaje);
  }

  protected elegir(p: Parte): void {
    this.elegido.emit({ id: p.id, codigo: p.codigo, nombre: p.nombre });
    this.abierta.set(false);
  }
}
