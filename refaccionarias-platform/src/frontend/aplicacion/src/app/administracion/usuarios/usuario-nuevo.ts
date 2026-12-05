import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { ENTORNO } from '@nucleo';
import { ContrasenaTemporal as TemporalDelServidor } from '@nucleo/administracion';
import { Usuario } from '@nucleo/administracion';
import { AdministracionServicio } from '@nucleo/administracion';
import {
  Aviso,
  Boton,
  Campo,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { PREGUNTA_DE_DESCARTE } from '../../inventarios/captura-sesion';
import { confirmar, type DatosDeConfirmacion } from '../compartido/confirmacion';

/**
 * Cierre de un alta o edición de administración (IT-335, F3 y F5). Con la escritura en vuelo solo se cierra tras
 * confirmar que puede quedar aplicada (con `alSoltar`, para que quien abrió vuelva a leer); si no, pregunta cuando `hay`
 * captura. Devuelve si la persona ya lo soltó así: la respuesta que llegue después solo se avisa. Debe llamarse en el
 * constructor del componente.
 */
export function guardarCierreConEnvio<R>(
  ref: RefSuperposicion<R>,
  opciones: {
    readonly enVuelo: () => boolean;
    readonly pregunta: DatosDeConfirmacion;
    readonly hay?: () => boolean;
    readonly alSoltar?: R;
  },
): () => boolean {
  const superposicion = inject(SuperposicionServicio);
  let destruido = false;
  let soltado = false;
  inject(DestroyRef).onDestroy(() => (destruido = true));
  ref.guardia = async () => {
    if (!opciones.enVuelo())
      return opciones.hay?.() ? confirmar(superposicion, PREGUNTA_DE_DESCARTE) : true;
    // Si la respuesta llegó mientras se preguntaba, el diálogo ya se cerró con ella.
    if ((await confirmar(superposicion, opciones.pregunta)) && !destruido) {
      soltado = true;
      ref.cerrar(opciones.alSoltar);
    }
    return false;
  };
  return () => soltado;
}

const PREGUNTA_ALTA_EN_VUELO = {
  titulo: 'Alta sin respuesta',
  mensaje:
    'El usuario puede quedar creado. Si cierras ahora, su contraseña temporal no se mostrará y habrá que restablecerla desde su ficha. Antes de crearlo otra vez, vuelve a abrir la lista y revisa. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

/** Lo que el alta devuelve a la lista: el usuario y, si el servidor la generó, su contraseña temporal. */
export interface UsuarioNuevoResultado {
  readonly usuario: Usuario;
  readonly temporal: TemporalDelServidor | null;
}

/**
 * Alta de usuario (IT-016, alcance 2). Con la bandera `contrasenaInicialGeneradaPorServidor` apagada
 * (IT-011) el administrador captura la contraseña inicial; con la bandera encendida (IT-015) no se
 * manda ninguna y el servidor entrega una temporal, que se muestra una sola vez. La contraseña
 * capturada se vacía al enviar y al cerrar.
 */
@Component({
  selector: 'app-usuario-nuevo',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="crear($event)">
      @if (error(); as texto) {
        <ui-aviso tono="peligro">{{ texto }}</ui-aviso>
      }
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-campo etiqueta="Nombre de acceso" [(valor)]="nombreAcceso" [error]="errorAcceso()" />
      @if (capturaContrasena) {
        <ui-campo
          etiqueta="Contraseña inicial"
          tipo="password"
          [(valor)]="contrasena"
          [error]="errorContrasena()"
        />
        <p class="texto">Tendrá que cambiarla la primera vez que entre.</p>
      } @else {
        <p class="texto">
          El servidor genera una contraseña temporal y te la muestra una sola vez al terminar.
        </p>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="enviando()">
          Crear usuario
        </button>
      </div>
    </form>
  `,
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UsuarioNuevo {
  private readonly api = inject(AdministracionServicio);
  protected readonly ref = inject<RefSuperposicion<UsuarioNuevoResultado>>(RefSuperposicion);
  protected readonly capturaContrasena =
    inject(ENTORNO).banderas?.contrasenaInicialGeneradaPorServidor !== true;

  protected readonly nombre = signal('');
  protected readonly nombreAcceso = signal('');
  protected readonly contrasena = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorAcceso = signal<string | null>(null);
  protected readonly errorContrasena = signal<string | null>(null);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly soltado: () => boolean;

  constructor() {
    this.soltado = guardarCierreConEnvio(this.ref, {
      enVuelo: () => this.enviando(),
      pregunta: PREGUNTA_ALTA_EN_VUELO,
    });
    inject(DestroyRef).onDestroy(() => this.contrasena.set(''));
  }

  protected async crear(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre de la persona.');
    this.errorAcceso.set(this.nombreAcceso().trim() ? null : 'Escribe el nombre de acceso.');
    this.errorContrasena.set(
      !this.capturaContrasena || this.contrasena() ? null : 'Escribe la contraseña inicial.',
    );
    if (this.errorNombre() || this.errorAcceso() || this.errorContrasena()) return;

    this.enviando.set(true);
    const cuerpo = {
      nombreAcceso: this.nombreAcceso().trim(),
      nombre: this.nombre().trim(),
      ...(this.capturaContrasena ? { contrasena: this.contrasena() } : {}),
    };
    const r = await this.api.crearUsuario(cuerpo);
    this.enviando.set(false);
    // La contraseña capturada no se conserva, haya salido bien o mal.
    this.contrasena.set('');
    if (this.soltado()) {
      this.notificaciones.mostrar(
        r.ok
          ? `El usuario ${cuerpo.nombreAcceso} sí quedó creado. Para darle una contraseña, restablécela desde su ficha.`
          : `No hay confirmación de que se creara el usuario ${cuerpo.nombreAcceso}: ${r.error.mensaje}`,
      );
      return;
    }
    if (!r.ok) {
      this.error.set(r.error.mensaje);
      return;
    }
    const { contrasenaTemporal, venceEn, ...usuario } = r.valor;
    this.ref.cerrar({
      usuario,
      temporal: contrasenaTemporal ? { contrasenaTemporal, venceEn: venceEn ?? '' } : null,
    });
  }
}
