import { ChangeDetectionStrategy, Component, Injectable, computed, inject } from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { Compatibilidad } from '@nucleo/automotriz';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { EntradaDeTicket } from '@nucleo/ventas';
import type { LineaDeEntrada } from '@nucleo/ventas';
import { Boton, NotificacionServicio, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PERMISOS_VEN } from '../ventas/permisos';
import { contextoDeVehiculo } from './comun-aut';

/** El vehículo de **la consulta que mostró la parte**, no el que haya ahora en la pantalla (BR-AUT-008). */
export interface VehiculoDeConsulta {
  readonly configuracionId: string;
  /** «Marca Modelo año · motor X», con los datos que entregó el servidor al elegirlo. */
  readonly descripcion: string;
}

/**
 * El paso de una parte a la cotización (SPEC-AUT-001, «el vehículo de la búsqueda llega a la cotización»; D-13). Va solo
 * por la interfaz: junta las partes en la entrada de ticket de la venta, con el vehículo como contexto genérico. Una parte
 * sin aplicación al vehículo entra solo con confirmación, y un vehículo distinto del ya juntado nunca lo reemplaza en
 * silencio. No manda precio ni existencia.
 */
@Injectable({ providedIn: 'root' })
export class PaseACotizacion {
  private readonly sesion = inject(SesionServicio);
  private readonly entrada = inject(EntradaDeTicket);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly banderas = inject(ENTORNO).banderas;

  /** Sin las dos banderas o sin el permiso no hay acción ni cambio visible. */
  readonly activo = computed(
    () =>
      this.banderas?.venPos === true &&
      this.banderas.cotizaciones === true &&
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cotizar),
  );

  /** IT-748: cerrojo de la acción «Agregar» (botón o doble clic): mientras una corre, otra no entra. */
  private enCurso = false;

  /** `pidio`: quién pulsó «Agregar», leído antes de cualquier espera de quien llama. */
  async agregar(
    parte: LineaDeEntrada,
    vehiculo: VehiculoDeConsulta | null,
    compatibilidad?: Compatibilidad,
    pidio = this.sesion.usuario(),
  ): Promise<boolean> {
    if (this.enCurso) return false;
    this.enCurso = true;
    try {
      return await this.agregarSinCerrojo(parte, vehiculo, compatibilidad, pidio);
    } finally {
      this.enCurso = false;
    }
  }

  private async agregarSinCerrojo(
    parte: LineaDeEntrada,
    vehiculo: VehiculoDeConsulta | null,
    compatibilidad?: Compatibilidad,
    pidio = this.sesion.usuario(),
  ): Promise<boolean> {
    // Si mientras se esperaba o se preguntaba salió la sesión o entró otra persona, la respuesta ya no vale.
    const sigue = () => this.activo() && this.sesion.usuario() === pidio;
    if (!sigue()) return false;
    const contexto = vehiculo
      ? contextoDeVehiculo(vehiculo.configuracionId, vehiculo.descripcion)
      : null;
    if (vehiculo && compatibilidad === 'sinAplicacion') {
      const ok = await confirmar(this.superposicion, {
        titulo: 'Parte sin aplicación al vehículo',
        mensaje: `${parte.codigo} · ${parte.nombre} no tiene aplicación para ${vehiculo.descripcion}. No se presenta como compatible. ¿Agregarla a la cotización de todos modos?`,
        textoConfirmar: 'Agregar sin aplicación',
      });
      if (!ok || !sigue()) return false;
    }
    let reemplazar = false;
    if (contexto && this.entrada.tieneOtroContexto(contexto)) {
      reemplazar = await confirmar(this.superposicion, {
        titulo: 'Otro vehículo',
        mensaje: `Lo juntado es para «${this.entrada.contexto()?.texto}» y esta parte es de «${contexto.texto}». Si cambias el vehículo, las partes ya juntadas se quedan y la cotización llevará el nuevo. Con «Cancelar» no se agrega.`,
        textoConfirmar: 'Cambiar el vehículo',
      });
      if (!reemplazar || !sigue()) return false;
    }
    if (!this.entrada.agregar(parte, contexto, reemplazar)) return false;
    this.notificaciones.mostrar(
      compatibilidad === 'verificar' && vehiculo
        ? `${parte.codigo} agregada a la cotización. Compatibilidad: verificar.`
        : `${parte.codigo} agregada a la cotización`,
    );
    return true;
  }
}

/** Cuántas partes hay juntadas y «Ir a cotizar». Solo existe con la acción encendida y algo juntado. */
@Component({
  selector: 'app-barra-de-pase',
  imports: [Boton],
  template: `
    @if (pase.activo() && entrada.hay()) {
      <div class="herramientas" data-barra-de-pase>
        <p class="texto" role="status" data-contador>
          Partes para cotizar: {{ entrada.lineas().length }}
          @if (entrada.contexto(); as c) {
            <span class="ayuda"> · {{ c.texto }}</span>
          }
        </p>
        <button uiBoton type="button" data-ir-a-cotizar (click)="ir()">Ir a cotizar</button>
      </div>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BarraDePase {
  protected readonly pase = inject(PaseACotizacion);
  protected readonly entrada = inject(EntradaDeTicket);
  private readonly router = inject(Router);

  protected ir(): void {
    void this.router.navigateByUrl('/venta');
  }
}
