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
import { Selector } from '@ui/pesados';
import { confirmar } from '../compartido/confirmacion';
import { ETIQUETA_ESTADO_SUCURSAL, TONO_ESTADO_SUCURSAL } from '../compartido/etiquetas';
import { HEREDA, opcionesDeZona, zonasDelMotor } from './zona-horaria';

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
  imports: [Aviso, Boton, Campo, Insignia, Selector],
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
  /** La zona elegida: `HEREDA` (o vacío en texto libre) = sin zona propia (IT-476). */
  protected readonly zona = signal<string | null>(this.inicial?.zonaHoraria || HEREDA);
  protected readonly zonaTexto = signal(this.inicial?.zonaHoraria ?? '');
  protected readonly zonas = zonasDelMotor();
  protected readonly errorZona = signal<string | null>(null);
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
  /** La zona que se mandaría: `null` = heredar. */
  protected readonly zonaElegida = computed<string | null>(() => {
    const z = this.zonas ? this.zona() : this.zonaTexto().trim();
    return !z || z === HEREDA ? null : z;
  });
  protected readonly etiquetaHereda = computed(() => {
    const e = this.sucursal()?.zonaEfectiva;
    return this.sucursal()?.zonaHoraria || !e
      ? 'Hereda de la empresa'
      : `Hereda de la empresa (${e})`;
  });
  protected readonly opcionesZona = computed(() =>
    opcionesDeZona(this.zonas ?? [], this.etiquetaHereda(), this.sucursal()?.zonaHoraria ?? null),
  );
  protected readonly zonaCambiada = computed(
    () => this.zonaElegida() !== (this.sucursal()?.zonaHoraria || null),
  );
  protected readonly nombreCambiado = computed(
    () => this.nombre().trim() !== '' && this.nombre().trim() !== this.sucursal()?.nombre,
  );
  protected readonly hayCambios = computed(() => this.nombreCambiado() || this.zonaCambiada());

  protected cerrar(): void {
    this.ref.cerrar(this.cambio);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.deBaja()) return;
    this.error.set(null);
    this.errorZona.set(null);
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre de la sucursal.');
    const actual = this.sucursal();
    this.errorCodigo.set(
      actual || this.codigo().trim() ? null : 'Escribe el código de la sucursal.',
    );
    if (this.errorNombre() || this.errorCodigo()) return;
    this.ocupado.set(true);
    const r = actual
      ? await this.api.editarSucursal(
          actual.id,
          this.nombre().trim(),
          actual.version,
          this.zonaElegida(),
        )
      : await this.api.crearSucursal(
          this.codigo().trim(),
          this.nombre().trim(),
          this.zonaElegida(),
        );
    this.ocupado.set(false);
    if (!r.ok) {
      // Esta regla es de la zona: se explica junto a su campo y el valor anterior se conserva.
      if (r.error.codigo === 'core.sucursal.zona_con_operacion')
        this.errorZona.set(r.error.mensaje);
      else this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(actual ? 'Sucursal guardada' : 'Sucursal creada');
    if (!actual) this.ref.cerrar(true);
    else {
      this.cambio = true;
      this.sucursal.set(r.valor);
      this.nombre.set(r.valor.nombre);
      this.ponerZona(r.valor);
    }
  }

  private ponerZona(s: Sucursal): void {
    this.zona.set(s.zonaHoraria || HEREDA);
    this.zonaTexto.set(s.zonaHoraria ?? '');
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
      this.ponerZona(fresca);
      this.errorZona.set(null);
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
