import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IntentoLogico } from '@nucleo';
import type {
  CambioDeEquivalencia,
  DireccionDeEquivalencia,
  ErrorDeApi,
  Equivalencia,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { sinVacio } from '../ter-cat/comun';
import { SelectorConcepto } from './selector-concepto';

export interface DatosDeEquivalenciasDeConcepto {
  readonly conceptoId: string;
  readonly codigo: string;
  /** Escribir exige `cat.producto.administrar`; leer, `cat.producto.consultar`. */
  readonly puedeEscribir: boolean;
}

const DIRECCIONES: OpcionSegmentada<DireccionDeEquivalencia>[] = [
  { valor: 'bidireccional', etiqueta: 'En los dos sentidos' },
  { valor: 'direccional', etiqueta: 'Solo este por aquel' },
];

/**
 * Equivalencias generales de un producto (IT-029, C6; SPEC-CAT-001 §5.1, FR-CAT-015). «Direccional»: el producto se
 * puede sustituir por el equivalente y no al revés; «en los dos sentidos»: vale en ambos. La compatibilidad vehicular y
 * las referencias cruzadas no son de aquí (AUT). Una equivalencia no se borra: se desactiva.
 */
@Component({
  selector: 'app-concepto-equivalencias',
  imports: [Aviso, Boton, Campo, RouterLink, SelectorConcepto, Segmentado],
  template: `
    @if (error(); as e) {
      <ui-aviso tono="peligro" data-error>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    } @else if (cargado() && lista().length === 0) {
      <p class="texto" data-vacio>Este producto todavía no tiene equivalencias.</p>
    }
    <ul class="lista" aria-label="Equivalencias del producto">
      @for (q of lista(); track q.id) {
        <li data-equivalencia>
          <span>
            <strong>{{ q.equivalenteCodigo }}</strong> · {{ q.equivalenteNombre }} ·
            {{ q.direccion === 'bidireccional' ? 'En los dos sentidos' : 'Direccional' }}
            @if (q.nota) {
              · {{ q.nota }}
            }
            @if (!q.activa) {
              · Inactiva
            }
          </span>
          @if (q.inversa) {
            <span class="ayuda" data-inversa>
              La declaró otro producto: se cambia desde
              <a
                routerLink="/catalogo/conceptos"
                [queryParams]="{ q: q.equivalenteCodigo }"
                (click)="ref.cerrar()"
                >{{ q.equivalenteCodigo }}</a>.
            </span>
          } @else if (datos.puedeEscribir) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              [attr.aria-label]="'Editar la equivalencia con ' + q.equivalenteCodigo"
              (click)="editar(q)"
            >
              Editar
            </button>
            <button
              uiBoton
              type="button"
              variante="fantasma"
              [attr.aria-label]="
                (q.activa ? 'Desactivar' : 'Activar') +
                ' la equivalencia con ' +
                q.equivalenteCodigo
              "
              (click)="alternar(q)"
            >
              {{ q.activa ? 'Desactivar' : 'Activar' }}
            </button>
          }
        </li>
      }
    </ul>
    @if (datos.puedeEscribir) {
      <form class="formulario" novalidate (submit)="guardar($event)" data-formulario>
        <h3>{{ enEdicion() ? 'Editar equivalencia' : 'Agregar equivalencia' }}</h3>
        @if (errorDeGuardado(); as e) {
          <ui-aviso tono="peligro" data-error-guardado>{{ e.mensaje }}</ui-aviso>
        }
        @if (!enEdicion()) {
          <app-selector-concepto
            etiqueta="Producto equivalente"
            [error]="errorEquivalente()"
            [(valor)]="equivalenteId"
          />
        }
        <ui-segmentado
          etiqueta="Sentido"
          [opciones]="direcciones"
          [valor]="direccion()"
          (valorChange)="direccion.set($event ?? 'bidireccional')"
        />
        <ui-campo etiqueta="Nota" [(valor)]="nota" />
        <div class="acciones">
          @if (enEdicion()) {
            <button uiBoton type="button" variante="fantasma" (click)="cancelarEdicion()">
              Cancelar
            </button>
          }
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            {{ enEdicion() ? 'Guardar cambios' : 'Agregar equivalencia' }}
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConceptoEquivalencias {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeEquivalenciasDeConcepto;
  private intento = new IntentoLogico();

  protected readonly direcciones = DIRECCIONES;
  protected readonly lista = signal<readonly Equivalencia[]>([]);
  protected readonly cargado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorDeGuardado = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly enEdicion = signal<Equivalencia | null>(null);
  protected readonly equivalenteId = signal<string | null>(null);
  protected readonly direccion = signal<DireccionDeEquivalencia>('bidireccional');
  protected readonly nota = signal('');
  protected readonly errorEquivalente = signal<string | null>(null);

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const r = await this.api.listarEquivalencias(this.datos.conceptoId, { pagina: 1, tamano: 200 });
    this.cargado.set(true);
    if (r.ok) this.lista.set(r.valor.datos);
    else {
      this.lista.set([]);
      this.error.set(r.error);
    }
  }

  protected editar(q: Equivalencia): void {
    this.enEdicion.set(q);
    this.direccion.set(q.direccion);
    this.nota.set(q.nota ?? '');
    this.errorDeGuardado.set(null);
    this.intento = new IntentoLogico();
  }

  protected cancelarEdicion(): void {
    this.enEdicion.set(null);
    this.direccion.set('bidireccional');
    this.nota.set('');
    this.errorDeGuardado.set(null);
  }

  protected async alternar(q: Equivalencia): Promise<void> {
    await this.enviarCambio(q, { activa: !q.activa, version: q.version });
  }

  private async enviarCambio(q: Equivalencia, cuerpo: CambioDeEquivalencia): Promise<boolean> {
    this.ocupado.set(true);
    this.errorDeGuardado.set(null);
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarEquivalencia(this.datos.conceptoId, q.id, cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.errorDeGuardado.set(r.error);
      return false;
    }
    this.notificaciones.mostrar('Cambios guardados');
    await this.cargar();
    return true;
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.errorDeGuardado.set(null);
    const q = this.enEdicion();
    if (q) {
      const cuerpo: CambioDeEquivalencia = {
        ...(this.direccion() !== q.direccion ? { direccion: this.direccion() } : {}),
        ...(this.nota().trim() !== (q.nota ?? '') ? { nota: this.nota().trim() } : {}),
        version: q.version,
      };
      if (await this.enviarCambio(q, cuerpo)) this.cancelarEdicion();
      return;
    }
    const equivalente = this.equivalenteId();
    this.errorEquivalente.set(equivalente ? null : 'Elige el producto equivalente.');
    if (!equivalente) return;
    const cuerpo = {
      equivalenteId: equivalente,
      direccion: this.direccion(),
      ...(sinVacio(this.nota()) ? { nota: sinVacio(this.nota()) as string } : {}),
    };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.crearEquivalencia(this.datos.conceptoId, cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.errorDeGuardado.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Equivalencia agregada');
    this.equivalenteId.set(null);
    this.nota.set('');
    this.direccion.set('bidireccional');
    await this.cargar();
  }
}
