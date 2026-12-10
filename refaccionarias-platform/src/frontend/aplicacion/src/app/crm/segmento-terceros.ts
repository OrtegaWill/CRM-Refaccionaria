import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { CrmServicio, type ErrorDeApi, type TerceroDeSegmento } from '@nucleo/crm';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { ColumnaTabla, Tabla } from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { importeConMoneda } from './segmento-etiquetas';
import { fechaCorta } from './etiquetas';

export interface DatosDeSegmentoTerceros {
  readonly id: string;
  readonly nombre: string;
}

export const TAMANO_DE_TERCEROS_DE_SEGMENTO = 50;

/**
 * Terceros de un segmento, paginados (SPEC-CRM-002 §6 punto 6). Solo lectura. «Días sin compra» es un entero de 1 en
 * adelante, sin coma, y vacío no filtra. El servidor calcula y pone el límite; si el recorrido es demasiado grande, se
 * muestra su mensaje y no se intenta otra vez con los mismos criterios.
 */
@Component({
  selector: 'app-segmento-terceros',
  imports: [Aviso, Boton, Campo, PiePaginacion, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-segmento-terceros">
      <h2 id="titulo-segmento-terceros">Terceros de «{{ datos.nombre }}»</h2>

      <form class="herramientas" novalidate (submit)="aplicar($event)">
        <ui-campo
          etiqueta="Días sin compra (opcional)"
          [(valor)]="dias"
          [error]="errorDias()"
        />
        <button uiBoton type="submit" variante="secundario">Aplicar</button>
      </form>

      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else {
        <div class="contenedor-tabla">
          <ui-tabla
            etiqueta="Terceros del segmento"
            [columnas]="columnas()"
            [filas]="filas()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            tituloVacio="Ningún tercero cumple el segmento."
            varianteVacio="sin-resultados"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="tamano"
          [cargando]="cargando()"
          elementos="terceros"
          (ir)="irA($event)"
        />
      }

      <div class="acciones">
        <button uiBoton type="button" variante="primario" (click)="ref.cerrar()">Cerrar</button>
      </div>

      <ng-template #celdaUltimaCompra let-t>
        @if (t.ultimaCompra; as u) {
          {{ fechaCorta(u.fecha) }} · {{ u.folio }} · {{ importe(u.total, u.moneda) }}
        } @else {
          Sin compras
        }
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SegmentoTerceros {
  private readonly api = inject(CrmServicio);
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeSegmentoTerceros;
  protected readonly tamano = TAMANO_DE_TERCEROS_DE_SEGMENTO;
  protected readonly fechaCorta = fechaCorta;
  protected readonly importe = importeConMoneda;

  protected readonly dias = signal('');
  protected readonly diasAplicados = signal<number | undefined>(undefined);
  protected readonly errorDias = signal<string | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly filas = signal<readonly TerceroDeSegmento[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  private consulta = 0;

  private readonly celdaUltimaCompra = viewChild<TemplateRef<{ $implicit: TerceroDeSegmento }>>(
    'celdaUltimaCompra',
  );
  protected readonly columnas = computed<ColumnaTabla<TerceroDeSegmento>[]>(() => [
    { clave: 'nombre', encabezado: 'Nombre', peso: 3, valor: (t) => t.nombre },
    {
      clave: 'ultimaCompra',
      encabezado: 'Última compra',
      peso: 4,
      plantilla: this.celdaUltimaCompra(),
    },
  ]);
  protected readonly claveFila = (t: TerceroDeSegmento) => t.terceroId;

  constructor() {
    void this.cargar();
  }

  protected aplicar(evento: Event): void {
    evento.preventDefault();
    const texto = this.dias().trim();
    this.errorDias.set(null);
    if (texto !== '' && !/^[1-9][0-9]*$/.test(texto)) {
      this.errorDias.set('Escriba un número entero de días, sin coma (1 o más).');
      return;
    }
    this.diasAplicados.set(texto === '' ? undefined : Number(texto));
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarTercerosDeSegmento(this.datos.id, {
      pagina: this.pagina(),
      tamano: this.tamano,
      ...(this.diasAplicados() === undefined ? {} : { diasSinCompra: this.diasAplicados() }),
    });
    // Una respuesta vieja que llega tarde no pisa a la última consulta.
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.filas.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.filas.set([]);
      this.error.set(r.error);
    }
  }
}
