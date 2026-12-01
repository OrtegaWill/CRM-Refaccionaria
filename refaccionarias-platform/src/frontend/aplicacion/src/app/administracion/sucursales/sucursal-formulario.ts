import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { AccionDeSucursal, Sucursal } from '@nucleo/administracion';
import { AdministracionServicio, ErrorUi } from '@nucleo/administracion';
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
import { confirmar } from '../compartido/confirmacion';
import { ETIQUETA_ESTADO_SUCURSAL, TONO_ESTADO_SUCURSAL } from '../compartido/etiquetas';

/** `null`: sucursal nueva. */
export type DatosDeSucursalFormulario = Sucursal | null;

/**
 * Alta y edición de una sucursal, con su ciclo de vida (IT-016, alcance 4): suspender y reactivar
 * piden confirmación; la baja es definitiva (DEC-075) y exige escribir el código de la sucursal.
 * El código no se edita. Una sucursal de baja es solo de consulta. El panel se cierra con `true`
 * cuando algo cambió.
 */
@Component({
  selector: 'app-sucursal-formulario',
  imports: [Aviso, Boton, Campo, Insignia],
  templateUrl: './sucursal-formulario.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SucursalFormulario {
  private readonly api = inject(AdministracionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly inicial = inject(DATOS_SUPERPOSICION) as DatosDeSucursalFormulario;

  protected readonly sucursal = signal<Sucursal | null>(this.inicial);
  protected readonly codigo = signal(this.inicial?.codigo ?? '');
  protected readonly nombre = signal(this.inicial?.nombre ?? '');
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  /** Hubo algún cambio confirmado por el servidor: al cerrar, la lista se recarga. */
  private cambio = false;

  protected readonly nueva = this.inicial === null;
  protected readonly deBaja = computed(() => this.sucursal()?.estado === 'baja');
  protected readonly etiquetaEstado = computed(() => {
    const s = this.sucursal();
    return s ? ETIQUETA_ESTADO_SUCURSAL[s.estado] : '';
  });
  protected readonly tonoEstado = computed(() => {
    const s = this.sucursal();
    return TONO_ESTADO_SUCURSAL[s?.estado ?? 'activa'];
  });
  protected readonly nombreCambiado = computed(
    () => this.nombre().trim() !== '' && this.nombre().trim() !== this.sucursal()?.nombre,
  );

  protected cerrar(): void {
    this.ref.cerrar(this.cambio);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.deBaja()) return;
    this.error.set(null);
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre de la sucursal.');
    const actual = this.sucursal();
    this.errorCodigo.set(
      actual || this.codigo().trim() ? null : 'Escribe el código de la sucursal.',
    );
    if (this.errorNombre() || this.errorCodigo()) return;
    this.ocupado.set(true);
    const r = actual
      ? await this.api.editarSucursal(actual.id, this.nombre().trim(), actual.version)
      : await this.api.crearSucursal(this.codigo().trim(), this.nombre().trim());
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(actual ? 'Sucursal guardada' : 'Sucursal creada');
    if (!actual) this.ref.cerrar(true);
    else {
      this.cambio = true;
      this.sucursal.set(r.valor);
      this.nombre.set(r.valor.nombre);
    }
  }

  /** Tras un 409 de versión: vuelve a leer la lista y toma esta sucursal, descartando lo escrito. */
  protected async recargar(): Promise<void> {
    const actual = this.sucursal();
    if (!actual) return;
    this.ocupado.set(true);
    const r = await this.api.listarSucursales({ pagina: 1, tamano: 200 });
    this.ocupado.set(false);
    const fresca = r.ok ? r.valor.datos.find((s) => s.id === actual.id) : undefined;
    if (r.ok && fresca) {
      this.sucursal.set(fresca);
      this.nombre.set(fresca.nombre);
      this.error.set(null);
      this.cambio = true;
    } else {
      this.error.set(
        r.ok
          ? { clase: 'no-existe', mensaje: 'No existe o no tienes acceso.', recargar: false }
          : r.error,
      );
    }
  }

  protected async cambiarEstado(accion: AccionDeSucursal): Promise<void> {
    const s = this.sucursal();
    if (this.ocupado() || !s) return;
    const textos: Record<
      AccionDeSucursal,
      { titulo: string; mensaje: string; boton: string; exito: string }
    > = {
      suspender: {
        titulo: 'Suspender sucursal',
        mensaje: `${s.nombre} dejará de aceptar operaciones nuevas, pero conserva su historia. Puedes reactivarla después.`,
        boton: 'Suspender',
        exito: 'Sucursal suspendida',
      },
      reactivar: {
        titulo: 'Reactivar sucursal',
        mensaje: `${s.nombre} volverá a aceptar operaciones.`,
        boton: 'Reactivar',
        exito: 'Sucursal reactivada',
      },
      baja: {
        titulo: 'Dar de baja la sucursal',
        mensaje: `La baja de ${s.nombre} es definitiva: conserva su historia en solo lectura, no se puede editar ni reactivar y no recibe operaciones.`,
        boton: 'Dar de baja',
        exito: 'Sucursal dada de baja',
      },
    };
    const t = textos[accion];
    const acepta = await confirmar(this.superposicion, {
      titulo: t.titulo,
      mensaje: t.mensaje,
      textoConfirmar: t.boton,
      destructiva: accion !== 'reactivar',
      palabraClave: accion === 'baja' ? s.codigo : undefined,
    });
    if (!acepta) return;
    this.ocupado.set(true);
    this.error.set(null);
    const r = await this.api.cambiarEstadoDeSucursal(s.id, accion);
    this.ocupado.set(false);
    if (r.ok) {
      this.cambio = true;
      this.sucursal.set(r.valor);
      this.notificaciones.mostrar(t.exito);
    } else {
      this.error.set(r.error);
    }
  }
}
