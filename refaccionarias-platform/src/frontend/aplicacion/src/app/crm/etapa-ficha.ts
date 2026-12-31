import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import {
  CrmServicio,
  type CambioDeEtapa,
  type DatosDeEtapa,
  type ErrorDeApi,
  type Etapa,
  type ResultadoApi,
  type TipoDeEtapa,
} from '@nucleo/crm';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PREGUNTA_DE_DESCARTE, capturaDeLaSesion } from '../inventarios/captura-sesion';

export interface DatosDeEtapaFicha {
  /** Sin etapa es un alta. */
  readonly etapa: Etapa | null;
}

export const TIPOS_DE_ETAPA: readonly { valor: TipoDeEtapa; etiqueta: string }[] = [
  { valor: 'abierta', etiqueta: 'Abierta' },
  { valor: 'ganada', etiqueta: 'Ganada' },
  { valor: 'perdida', etiqueta: 'Perdida' },
];
const ESTADOS = [
  { valor: 'si', etiqueta: 'Activa' },
  { valor: 'no', etiqueta: 'Desactivada' },
];
const MAXIMO_NOMBRE = 80;

/**
 * Alta y corrección de una etapa del embudo (SPEC-CRM-002 §4 y §9; US-CRM-013). Los datos (nombre, orden, probabilidad) los
 * captura el cliente: nada se propone. Corregir manda `version` y solo lo que cambió; el tipo no se cambia. Un 409 de versión
 * no se reenvía: se relee la etapa y se avisa. Desactivar con oportunidades abiertas lo niega el servidor (422).
 * Respuesta perdida: el envío queda congelado y se repite con la misma clave (L27).
 */
@Component({
  selector: 'app-etapa-ficha',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si la etapa se guardó: no llegó la respuesta. Repita el mismo envío; no se
          duplicará.
          <button uiBoton type="button" data-reintentar (click)="reintentar()">
            Repetir el envío
          </button>
        </ui-aviso>
      } @else if (aviso(); as a) {
        <ui-aviso tono="advertencia" data-releida>{{ a }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Nombre"
        [(valor)]="nombre"
        [error]="errorNombre()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Orden (entero, 0 o más)"
        [(valor)]="orden"
        [error]="errorOrden()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Probabilidad base (0 a 100)"
        [(valor)]="probabilidad"
        [error]="errorProbabilidad()"
        [deshabilitado]="bloqueado()"
      />
      @if (esAlta()) {
        <ui-selector
          etiqueta="Tipo"
          [opciones]="tipos"
          [(valor)]="tipo"
          [error]="errorTipo()"
          [deshabilitado]="bloqueado()"
        />
      } @else {
        <p class="texto" data-tipo>Tipo: {{ etiquetaDelTipo() }} (no se cambia).</p>
        <ui-selector
          etiqueta="Estado"
          [opciones]="estados"
          [(valor)]="activa"
          [deshabilitado]="bloqueado()"
        />
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="bloqueado()">Guardar</button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EtapaFicha {
  private readonly api = inject(CrmServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeEtapaFicha;
  protected readonly ref = inject<RefSuperposicion<Etapa | false>>(RefSuperposicion);
  private readonly envio = new EnvioCongelado<null, ResultadoApi<Etapa>>();
  private readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Etapa sin confirmar',
        mensaje:
          'La etapa pudo quedar guardada. Si cierra, revise la lista antes de capturarla otra vez.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      this.hayCambios() ? confirmar(this.superposicion, PREGUNTA_DE_DESCARTE) : true,
  });

  protected readonly tipos = TIPOS_DE_ETAPA;
  protected readonly estados = ESTADOS;
  private actual: Etapa | null = this.datos.etapa;
  protected readonly esAlta = computed(() => this.datos.etapa === null);
  protected readonly nombre = signal(this.actual?.nombre ?? '');
  protected readonly orden = signal(this.actual ? String(this.actual.orden) : '');
  protected readonly probabilidad = signal(this.actual ? String(this.actual.probabilidadBase) : '');
  protected readonly tipo = signal<TipoDeEtapa | null>(null);
  protected readonly activa = signal<string | null>(this.actual?.activa === false ? 'no' : 'si');
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorOrden = signal<string | null>(null);
  protected readonly errorProbabilidad = signal<string | null>(null);
  protected readonly errorTipo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly bloqueado = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  protected readonly etiquetaDelTipo = computed(
    () => TIPOS_DE_ETAPA.find((t) => t.valor === this.actual?.tipo)?.etiqueta ?? '',
  );

  constructor() {
    capturaDeLaSesion(
      () => this.hayCambios() || this.porConfirmar(),
      () => this.envio.descartar(),
    );
  }

  private hayCambios(): boolean {
    const a = this.actual;
    if (!a)
      return (
        this.nombre().trim() !== '' ||
        this.orden().trim() !== '' ||
        this.probabilidad().trim() !== '' ||
        this.tipo() !== null
      );
    return (
      this.nombre().trim() !== a.nombre ||
      this.orden().trim() !== String(a.orden) ||
      this.probabilidad().trim() !== String(a.probabilidadBase) ||
      (this.activa() === 'si') !== a.activa
    );
  }

  /** Enteros sin signo ni decimales ni coma: «1,5» no es 15. */
  private entero(texto: string, maximo: number): number | null {
    const t = texto.trim();
    if (!/^\d{1,9}$/.test(t)) return null;
    const n = Number(t);
    return n > maximo ? null : n;
  }

  private validar(): { nombre: string; orden: number; probabilidadBase: number } | null {
    for (const e of [this.errorNombre, this.errorOrden, this.errorProbabilidad, this.errorTipo])
      e.set(null);
    const nombre = this.nombre().trim();
    if (nombre === '') this.errorNombre.set('Escriba el nombre.');
    else if (nombre.length > MAXIMO_NOMBRE)
      this.errorNombre.set(`Admite hasta ${MAXIMO_NOMBRE} caracteres.`);
    const orden = this.entero(this.orden(), 999_999_999);
    if (orden === null) this.errorOrden.set('Escriba un entero de 0 en adelante, sin comas.');
    const p = this.entero(this.probabilidad(), 100);
    if (p === null) this.errorProbabilidad.set('Escriba un entero de 0 a 100.');
    if (this.esAlta() && this.tipo() === null) this.errorTipo.set('Elija el tipo de etapa.');
    if (this.errorNombre() || orden === null || p === null || this.errorTipo()) return null;
    return { nombre, orden, probabilidadBase: p };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    this.aviso.set(null);
    const v = this.validar();
    if (!v) return;
    const a = this.actual;
    if (!a) {
      const cuerpo: DatosDeEtapa = { ...v, tipo: this.tipo() as TipoDeEtapa };
      await this.enviar(() => this.envio.enviar(null, (k) => this.api.crearEtapa(cuerpo, k)));
      return;
    }
    // Solo lo que cambió, y la versión que se leyó.
    const cambio: CambioDeEtapa = {
      version: a.version,
      ...(v.nombre === a.nombre ? {} : { nombre: v.nombre }),
      ...(v.orden === a.orden ? {} : { orden: v.orden }),
      ...(v.probabilidadBase === a.probabilidadBase
        ? {}
        : { probabilidadBase: v.probabilidadBase }),
      ...((this.activa() === 'si') === a.activa ? {} : { activa: this.activa() === 'si' }),
    };
    if (Object.keys(cambio).length === 1) {
      this.ref.cerrar(false);
      return;
    }
    await this.enviar(() => this.envio.enviar(null, (k) => this.api.cambiarEtapa(a.id, cambio, k)));
  }

  protected async reintentar(): Promise<void> {
    await this.enviar(() => this.envio.reintentar());
  }

  private async enviar(
    hacer: () => ReturnType<EnvioCongelado<null, ResultadoApi<Etapa>>['enviar']>,
  ): Promise<void> {
    const e = await this.operacion.enviar(hacer);
    if (!e) return;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        e.resultado.ok
          ? 'La etapa que usted cerr� sí quedó guardada.'
          : `La etapa no se guardó: ${e.resultado.error.mensaje}`,
      );
      return;
    }
    if (this.ref.cerrada || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.notificaciones.mostrar(this.esAlta() ? 'Etapa registrada' : 'Etapa actualizada');
      this.ref.cerrar(r.valor);
      return;
    }
    if (r.error.codigo === 'core.version_obsoleta') {
      await this.releer();
      return;
    }
    this.error.set(r.error);
  }

  /** Otra persona la cambió: se lee lo vigente y se conserva lo escrito solo si lo vigente no lo pisa; no se reenvía. */
  private async releer(): Promise<void> {
    const id = this.actual?.id;
    const r = await this.api.listarTodasLasEtapas();
    const fresca = r.ok ? r.valor.datos.find((x) => x.id === id) : undefined;
    if (!fresca) {
      this.error.set(r.ok ? ({ mensaje: 'La etapa ya no existe.' } as ErrorDeApi) : r.error);
      return;
    }
    this.actual = fresca;
    this.nombre.set(fresca.nombre);
    this.orden.set(String(fresca.orden));
    this.probabilidad.set(String(fresca.probabilidadBase));
    this.activa.set(fresca.activa ? 'si' : 'no');
    this.aviso.set(
      'Otra persona cambió esta etapa. Se muestran los datos vigentes; revise y guarde de nuevo si hace falta.',
    );
  }
}
