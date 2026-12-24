import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import { MONEDA } from '@nucleo/formato/formato';
import { PosServicio, anticiposSinResolver, cobrosPendientesDe } from '@nucleo/pos';
import { AVISO_SIN_PESTANA, pestanaDisponible } from '@nucleo/comun/operacion-con-diario';
import { AnticiposServicio, VentasServicio } from '@nucleo/ventas';
import type { Anticipo } from '@nucleo/ventas';
import { Aviso, Boton, Campo, SuperposicionServicio } from '@ui';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { AnticipoDetalle, DatosDelAnticipo } from './anticipo-detalle';
import { AnticipoCapturado, AnticipoRecibir, DatosDeAnticipoRecibir } from './anticipo-recibir';
import { ControladorDeCobro } from './cobro';
import { CobroDialogo, DatosDelDialogoDeCobro } from './cobro-dialogo';
import { abrirComprobante } from './comprobante';
import { EnvioSinRespuesta } from './envio-sin-respuesta';
import { PERMISOS_VEN } from './permisos';

export const ESTADOS_DE_ANTICIPO = {
  vigente: 'Vigente',
  aplicado: 'Aplicado',
  devuelto: 'Devuelto',
} as const;

const SIN_CONFIRMAR =
  'Hay un anticipo sin confirmar. No recibas otro hasta saber si ese quedó registrado.';

/**
 * Anticipos (IT-101; SPEC-VEN-003 §5.1): consultar, recibir en caja y abrir uno para devolverlo. Recibir usa el mismo envío
 * congelado y diario que un cobro: con la respuesta perdida se repite ese mismo envío o se consulta, y **no se recibe otro**
 * mientras haya uno sin resolver.
 */
@Component({
  selector: 'app-anticipos',
  imports: [Aviso, Boton, Campo, EnvioSinRespuesta, ListaInv],
  template: `
    @if (aviso(); as a) {
      <ui-aviso tono="advertencia" data-aviso-anticipo>{{ a }}</ui-aviso>
    }
    <app-envio-sin-respuesta [controlador]="controlador" (resuelta)="alResolver($event.existe)" />
    <app-lista-inv
      titulo="Anticipos"
      etiquetaTabla="Anticipos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para los anticipos"
      [revision]="revision()"
      tituloVacio="No hay anticipos"
      descripcionVacio="Los anticipos que se reciban en caja aparecen aquí."
      elementos="anticipos"
    >
      <div filtros class="herramientas">
        <ui-campo etiqueta="Folio" [(valor)]="folio" />
        <label>
          <input
            type="checkbox"
            data-con-saldo
            [checked]="conSaldo()"
            (change)="conSaldo.set(!conSaldo())"
          />
          Solo con saldo
        </label>
        @if (puedeRecibir()) {
          <button uiBoton type="button" variante="primario" data-recibir (click)="recibir()">
            Recibir anticipo
          </button>
        }
      </div>
    </app-lista-inv>
    <ng-template #celdaAcciones let-a>
      <button
        tamano="compacto"
        uiBoton
        type="button"
        [attr.aria-label]="'Ver ' + a.folio"
        (click)="ver(a)"
      >
        Ver
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Anticipos {
  private readonly api = inject(AnticiposServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Anticipo }>>('celdaAcciones');

  protected readonly folio = signal('');
  protected readonly conSaldo = signal(false);
  protected readonly aviso = signal<string | null>(null);
  protected readonly revision = computed(() => `${this.folio().trim()}|${this.conSaldo()}`);
  protected readonly controlador = new ControladorDeCobro(
    inject(PosServicio),
    inject(VentasServicio),
    () => this.sesion.usuario(),
    this.api,
  );

  /** IT-109: sin la marca de la pestaña no se recibe dinero ni se toca el diario. */
  private sinPestana = false;
  /** Cambia al salir la sesión y al destruirse: lo que venga de antes ya no sigue (IT-185). */
  private vigencia = 0;

  private tiene(p: string): boolean {
    return tienePermiso(this.sesion.permisos(), p);
  }
  protected readonly puedeVer = computed(() => this.tiene(PERMISOS_VEN.anticipo));
  /** Recibir cobra en caja: los dos permisos. */
  protected readonly puedeRecibir = computed(
    () => this.puedeVer() && this.tiene(PERMISOS_VEN.cobrar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly columnas = computed(() => [
    { clave: 'folio', encabezado: 'Folio', valor: (a: Anticipo) => a.folio },
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (a: Anticipo) => a.cliente.nombre },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra' as const,
      valor: (a: Anticipo) => formatearImporte(a.importe, a.moneda),
    },
    {
      clave: 'saldo',
      encabezado: 'Saldo',
      tipo: 'cifra' as const,
      valor: (a: Anticipo) => formatearImporte(a.saldo, a.moneda),
    },
    {
      clave: 'estado',
      encabezado: 'Estado',
      valor: (a: Anticipo) => ESTADOS_DE_ANTICIPO[a.estado],
    },
    { clave: 'fecha', encabezado: 'Recibido', valor: (a: Anticipo) => mostrarFecha(a.creadoEn) },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (a: Anticipo) => a.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({
      ...p,
      ...(this.folio().trim() ? { folio: this.folio().trim() } : {}),
      ...(this.conSaldo() ? { conSaldo: true } : {}),
    });

  constructor() {
    capturaDeLaSesion(
      () => this.controlador.sinRespuesta,
      () => {
        this.cortar();
        this.aviso.set(this.sinPestana ? AVISO_SIN_PESTANA : null);
      },
    );
    inject(DestroyRef).onDestroy(() => this.cortar());
    void this.recuperar();
  }

  private cortar(): void {
    this.vigencia++;
    this.controlador.descartar();
  }

  /** Al abrir: lo que el diario dejó sin resolver se consulta por su identificador; no se cobra otra vez. */
  private async recuperar(): Promise<void> {
    const usuario = this.sesion.usuario();
    if (usuario === null) return;
    const vigencia = this.vigencia;
    const disponible = await pestanaDisponible();
    if (!disponible) {
      this.sinPestana = true;
      this.aviso.set(AVISO_SIN_PESTANA);
    }
    if (!disponible || vigencia !== this.vigencia) return;
    for (const e of anticiposSinResolver(usuario)) {
      await this.controlador.recuperar(e);
      // Sin este corte, las entradas siguientes se apartarían con latidos que ya nadie detiene.
      if (vigencia !== this.vigencia) return;
      if (this.controlador.fase() === 'registrado') {
        this.aviso.set(
          `El anticipo sin confirmar sí quedó registrado: ${this.controlador.resuelto()?.folio}.`,
        );
        this.controlador.nuevaVenta();
        this.lista()?.recargar();
      } else if (this.controlador.fase() === 'no-registrado') {
        this.aviso.set('El anticipo sin confirmar no quedó registrado.');
        this.controlador.cancelarEnvio();
      }
    }
  }

  /** Un anticipo apartado se resolvió al consultarlo. */
  protected alResolver(existe: 'si' | 'no'): void {
    this.aviso.set(
      existe === 'si'
        ? 'El anticipo sin confirmar sí quedó registrado.'
        : 'El anticipo sin confirmar no quedó registrado.',
    );
    if (existe === 'si') this.lista()?.recargar();
  }

  private haySinConfirmar(): boolean {
    const usuario = this.sesion.usuario();
    return (
      this.controlador.sinRespuesta ||
      this.controlador.fase() === 'no-registrado' ||
      (usuario !== null && cobrosPendientesDe(usuario).some((e) => e.tipo === 'anticipo'))
    );
  }

  protected recibir(): void {
    if (this.sinPestana) {
      this.aviso.set(AVISO_SIN_PESTANA);
      return;
    }
    if (this.haySinConfirmar()) {
      this.aviso.set(SIN_CONFIRMAR);
      return;
    }
    this.aviso.set(null);
    this.controlador.nuevaVenta();
    const vigencia = this.vigencia;
    const ref = this.superposicion.abrirDialogo<AnticipoCapturado, DatosDeAnticipoRecibir>(
      AnticipoRecibir,
      { titulo: 'Recibir anticipo', datos: { conOrdenDeTaller: true } },
    );
    ref.cerrado.subscribe((a) => {
      if (a && vigencia === this.vigencia) this.cobrar(a);
    });
  }

  private cobrar(a: AnticipoCapturado): void {
    /** Estable mientras no se registre: reintentar tras un rechazo definitivo no estrena anticipo. */
    const anticipoId = uuidV7();
    /** La primera impresión no es copia; toda otra es reimpresión y queda en bitácora. */
    let impreso = false;
    const vigencia = this.vigencia;
    const datos: DatosDelDialogoDeCobro = {
      controlador: this.controlador,
      total: a.importe,
      // La moneda la fija el servidor; antes de recibir se muestra con la misma que usa el resto del cobro.
      moneda: MONEDA,
      etiquetaTotal: `Anticipo de ${a.cliente.nombre}`,
      parcial: false,
      textoDeCierre: 'Listo',
      imprimir: (id) => {
        abrirComprobante(this.superposicion, id, impreso, 'anticipo');
        impreso = true;
      },
      enviar: async (pagos) => {
        // Un diálogo que sobrevivió a su sesión no recibe dinero con la de otra persona.
        if (vigencia !== this.vigencia) return ref.cerrar();
        await this.controlador.recibirAnticipo({
          documentoTipo: 'ven.anticipo',
          documentoId: anticipoId,
          pagos,
          anticipo: {
            importe: a.importe,
            clienteId: a.cliente.id,
            ...(a.origenTipo ? { origenTipo: a.origenTipo, origenId: a.origenId } : {}),
            ...(a.observaciones ? { observaciones: a.observaciones } : {}),
          },
        });
      },
    };
    const ref = this.superposicion.abrirDialogo<'nueva', DatosDelDialogoDeCobro>(CobroDialogo, {
      titulo: 'Cobrar el anticipo',
      datos,
      ancho: 'amplio',
    });
    ref.cerrado.subscribe(() => {
      if (this.controlador.fase() === 'registrado') this.controlador.nuevaVenta();
      this.lista()?.recargar();
    });
  }

  protected ver(a: Anticipo): void {
    const datos: DatosDelAnticipo = { anticipoId: a.id };
    const ref = this.superposicion.abrirDialogo<void, DatosDelAnticipo>(AnticipoDetalle, {
      titulo: `Anticipo ${a.folio}`,
      datos,
      ancho: 'amplio',
    });
    ref.cerrado.subscribe(() => this.lista()?.recargar());
  }
}
