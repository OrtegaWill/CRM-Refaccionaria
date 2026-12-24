import {
  ChangeDetectionStrategy,
  Component,
  inject,
  output,
  signal,
  computed,
  input,
} from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { Certificado, ErrorDeApi } from '@nucleo/fiscal';
import { FiscalServicio } from '@nucleo/fiscal';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  EstadoVacio,
  Esqueleto,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { firstValueFrom } from 'rxjs';
import { mostrarFecha } from '../ter-cat/comun';
import { FormularioDeCertificado } from './certificado-formulario';
import { estadoDeVigencia, tonoDeVigencia } from './vigencia';

export interface DatosDeRetiro {
  readonly certificado: Certificado;
  /** Otra persona cambió el certificado: la lista hay que releerla, se cierre como se cierre el diálogo. */
  readonly alQuedarViejo: () => void;
}

/** Confirmación de retiro: borra la llave cifrada y deja de poderse sellar. */
@Component({
  selector: 'app-retirar-certificado',
  imports: [Aviso, Boton],
  template: `
    <form class="formulario" novalidate (submit)="confirmar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (e.recargar) {
            <button uiBoton type="button" (click)="ref.cerrar(false)">Cerrar y recargar</button>
          }
        </ui-aviso>
      }
      <p>
        Se retira el certificado {{ certificado.numero }} y se borra su llave. Sin un certificado
        activo se puede vender, pero no facturar.
      </p>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          [disabled]="ocupado() || error()?.recargar"
        >
          Retirar certificado
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RetirarCertificado {
  private readonly api = inject(FiscalServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeRetiro;
  protected readonly certificado = this.datos.certificado;
  private readonly intento = new IntentoLogico();
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async confirmar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.error()?.recargar) return;
    this.error.set(null);
    this.ocupado.set(true);
    const { id, version } = this.certificado;
    const r = await this.intento.ejecutar({ id, version }, (k) =>
      this.api.retirarCertificado(id, version, k),
    );
    this.ocupado.set(false);
    if (r.ok) {
      this.ref.cerrar(true);
      return;
    }
    this.error.set(r.error);
    if (r.error.recargar) this.datos.alQuedarViejo();
  }
}

/** Certificados de sello: solo número, RFC, nombre, vigencia y estado (SPEC-FIS-001 §6.1 punto 14). */
@Component({
  selector: 'app-seccion-certificados',
  imports: [Aviso, Boton, EstadoVacio, Esqueleto, Insignia],
  template: `
    <div class="seccion">
      <div class="ficha-cabecera">
        <h3>Certificados de sello</h3>
        <button uiBoton type="button" variante="primario" data-cargar (click)="abrirCarga()">
          Cargar certificado
        </button>
      </div>
      @if (cargando()) {
        <ui-esqueleto />
      } @else if (error(); as e) {
        <ui-estado-vacio variante="error" [titulo]="e.mensaje">
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else if (datos().length === 0) {
        <ui-estado-vacio titulo="Todavía no hay certificados">
          <button uiBoton accion type="button" (click)="abrirCarga()">Cargar el primero</button>
        </ui-estado-vacio>
      } @else {
        @for (aviso of avisos(); track aviso.texto) {
          <ui-aviso [tono]="aviso.tono" data-vigencia>{{ aviso.texto }}</ui-aviso>
        }
        <div class="desplazable">
          <table class="tabla-simple" aria-label="Certificados de sello">
            <thead>
              <tr>
                <th scope="col">Número</th>
                <th scope="col">RFC</th>
                <th scope="col">Nombre</th>
                <th scope="col">Vigencia</th>
                <th scope="col">Estado</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              @for (c of datos(); track c.id) {
                <tr>
                  <td>{{ c.numero }}</td>
                  <td>{{ c.rfc }}</td>
                  <td>{{ c.nombre }}</td>
                  <td>{{ fecha(c.vigenteDesde) }} a {{ fecha(c.vigenteHasta) }}</td>
                  <td><ui-insignia [tono]="tono(c)" [texto]="texto(c)" /></td>
                  <td>
                    @if (c.estado === 'activo') {
                      <button
                        uiBoton
                        tamano="compacto"
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="'Retirar ' + c.numero"
                        (click)="retirar(c)"
                      >
                        Retirar
                      </button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeccionCertificados {
  private readonly api = inject(FiscalServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  readonly cambio = output<void>();

  protected readonly datos = signal<readonly Certificado[]>([]);
  readonly diasDeAlerta = input<number | null | undefined>();
  protected readonly avisos = computed(() =>
    this.datos()
      .filter((c) => c.estado === 'activo')
      .flatMap((c) => {
        const v = this.vigencia(c);
        if (v.estado === 'vigente') return [];
        const texto =
          v.estado === 'vencido'
            ? `El certificado ${c.numero} está vencido.`
            : `El certificado ${c.numero} vence en ${v.dias} días. Aviso de ${v.aviso} días.`;
        return [{ tono: tonoDeVigencia(v), texto }];
      }),
  );
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly fecha = mostrarFecha;

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarCertificados();
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.datos.set(r.valor.datos);
  }

  private vigencia(c: Certificado) {
    return estadoDeVigencia(c.vigenteHasta, Date.now(), this.diasDeAlerta());
  }

  protected texto(c: Certificado): string {
    if (c.estado === 'retirado') return 'Retirado';
    const v = this.vigencia(c).estado;
    return v === 'vencido' ? 'Vencido' : v === 'por-vencer' ? 'Por vencer' : 'Activo';
  }

  protected tono(c: Certificado): 'neutra' | 'peligro' | 'advertencia' | 'correcto' {
    const t = this.texto(c);
    return t === 'Retirado'
      ? 'neutra'
      : t === 'Vencido'
        ? 'peligro'
        : t === 'Por vencer'
          ? 'advertencia'
          : 'correcto';
  }

  protected async abrirCarga(): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean>(FormularioDeCertificado, {
      titulo: 'Cargar certificado de sello',
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.refrescar();
  }

  protected async retirar(c: Certificado): Promise<void> {
    let viejo = false;
    const ref = this.superposicion.abrirDialogo<boolean, DatosDeRetiro>(RetirarCertificado, {
      titulo: 'Retirar certificado',
      datos: { certificado: c, alQuedarViejo: () => (viejo = true) },
      rol: 'alertdialog',
    });
    const retirado = (await firstValueFrom(ref.cerrado)) === true;
    if (retirado) this.notificaciones.mostrar('Certificado retirado');
    if (retirado || viejo) this.refrescar();
  }

  private refrescar(): void {
    void this.cargar();
    this.cambio.emit();
  }
}
