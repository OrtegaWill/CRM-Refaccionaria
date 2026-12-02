import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { Configuracion, ErrorDeApi } from '@nucleo/automotriz';
import { Aviso } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';

/** El vehículo que se eligió: la configuración y lo que se ve en pantalla de ella. */
export interface VehiculoElegido {
  readonly configuracionId: string;
  readonly marca: string;
  readonly modelo: string;
  readonly anio: number;
  readonly motor: string | null;
}

const TAMANO = 200;

/**
 * Selector de vehículo en cascada (SPEC-AUT-001 §5.1, FR-AUT-009): marca, modelo, año y motor, cada paso con lo que
 * existe en el servidor. Solo se ofrecen configuraciones que existen: no se inventa un motor para un modelo y año. El
 * motor se elige siempre (BR-AUT-002): aunque haya uno solo no se escoge por la persona, y una configuración sin motor
 * registrado se dice como tal. El año se deduce de las configuraciones del modelo; no se calcula nada de compatibilidad.
 * Emite `elegida` al elegir el motor. Todo con teclado: cada paso es un selector con búsqueda.
 */
@Component({
  selector: 'app-pasos-de-vehiculo',
  imports: [Aviso, Selector],
  template: `
    @if (error(); as e) {
      <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
    }
    <div class="pasos">
      <ui-selector
        etiqueta="Marca"
        marcador="Elige la marca"
        [buscable]="true"
        [opciones]="marcas()"
        [valor]="marcaId()"
        (valorChange)="elegirMarca($event)"
      />
      <ui-selector
        etiqueta="Modelo"
        marcador="Elige el modelo"
        [buscable]="true"
        [opciones]="modelos()"
        [deshabilitado]="!marcaId()"
        [valor]="modeloId()"
        (valorChange)="elegirModelo($event)"
      />
      <ui-selector
        etiqueta="Año"
        marcador="Elige el año"
        [buscable]="true"
        [opciones]="anios()"
        [deshabilitado]="!modeloId()"
        [valor]="anio()"
        (valorChange)="elegirAnio($event)"
      />
      <ui-selector
        etiqueta="Motor"
        marcador="Elige el motor"
        [opciones]="motores()"
        [deshabilitado]="!anio()"
        [valor]="configuracionId()"
        (valorChange)="elegirMotor($event)"
      />
    </div>
    @if (anio() && motores().length === 0 && !error()) {
      <ui-aviso tono="advertencia" data-sin-configuraciones>
        No hay configuraciones registradas para ese año. No se inventa un motor: prueba con otro
        año.
      </ui-aviso>
    }
  `,
  styles: `
    :host {
      display: block;
    }
    .pasos {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(calc(var(--space-12) * 4), 1fr));
      gap: var(--space-3);
      align-items: end;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PasosDeVehiculo {
  private readonly api = inject(AutomotrizServicio);

  readonly elegida = output<VehiculoElegido>();

  protected readonly marcas = signal<OpcionSelector[]>([]);
  protected readonly modelos = signal<OpcionSelector[]>([]);
  protected readonly anios = signal<OpcionSelector[]>([]);
  protected readonly motores = signal<OpcionSelector[]>([]);
  protected readonly marcaId = signal<string | null>(null);
  protected readonly modeloId = signal<string | null>(null);
  protected readonly anio = signal<string | null>(null);
  protected readonly configuracionId = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);

  private nombreMarca = '';
  private nombreModelo = '';
  private configuraciones: readonly Configuracion[] = [];
  /** Cada paso lleva su número: una respuesta vieja no pisa la de una elección más nueva. */
  private paso = 0;

  constructor() {
    void this.cargarMarcas();
  }

  private async cargarMarcas(): Promise<void> {
    const mia = ++this.paso;
    const r = await this.api.listarMarcas({ pagina: 1, tamano: TAMANO });
    if (mia !== this.paso) return;
    if (!r.ok) return this.error.set(r.error);
    this.marcas.set(r.valor.datos.map((m) => ({ valor: m.id, etiqueta: m.nombre })));
  }

  protected async elegirMarca(id: string | null): Promise<void> {
    if (!id || id === this.marcaId()) return;
    const mia = ++this.paso;
    this.marcaId.set(id);
    this.nombreMarca = this.marcas().find((o) => o.valor === id)?.etiqueta ?? '';
    this.reiniciar('modelo');
    const r = await this.api.listarModelos({ pagina: 1, tamano: TAMANO, marcaId: id });
    if (mia !== this.paso) return;
    if (!r.ok) return this.error.set(r.error);
    this.modelos.set(r.valor.datos.map((m) => ({ valor: m.id, etiqueta: m.nombre })));
  }

  protected async elegirModelo(id: string | null): Promise<void> {
    if (!id || id === this.modeloId()) return;
    const mia = ++this.paso;
    this.modeloId.set(id);
    this.nombreModelo = this.modelos().find((o) => o.valor === id)?.etiqueta ?? '';
    this.reiniciar('anio');
    const r = await this.todasLasConfiguraciones(id, null);
    if (mia !== this.paso) return;
    if (!r.ok) return this.error.set(r.error);
    const anios = [...new Set(r.valor.map((c) => c.anio))].sort((a, b) => b - a);
    this.anios.set(anios.map((a) => ({ valor: String(a), etiqueta: String(a) })));
  }

  protected async elegirAnio(valor: string | null): Promise<void> {
    const modelo = this.modeloId();
    if (!valor || !modelo || valor === this.anio()) return;
    const mia = ++this.paso;
    this.anio.set(valor);
    this.reiniciar('motor');
    const r = await this.todasLasConfiguraciones(modelo, Number(valor));
    if (mia !== this.paso) return;
    if (!r.ok) return this.error.set(r.error);
    this.configuraciones = r.valor;
    this.motores.set(
      r.valor.map((c) => ({
        valor: c.id,
        etiqueta: c.motor ? c.motor : 'Sin motor registrado',
      })),
    );
  }

  /**
   * Todas las configuraciones del modelo (y del año, si se da): con más de 200 se pide página por página, para no perder
   * años ni motores (DEC-130, punto 3). Si una página falla, falla el paso: nunca se muestra una lista a medias.
   */
  private async todasLasConfiguraciones(
    modeloId: string,
    anio: number | null,
  ): Promise<{ ok: true; valor: Configuracion[] } | { ok: false; error: ErrorDeApi }> {
    const todas: Configuracion[] = [];
    for (let pagina = 1; ; pagina++) {
      const r = await this.api.listarConfiguraciones({ pagina, tamano: TAMANO, modeloId, anio });
      if (!r.ok) return r;
      todas.push(...r.valor.datos);
      if (r.valor.datos.length === 0 || todas.length >= r.valor.total)
        return { ok: true, valor: todas };
    }
  }

  protected elegirMotor(id: string | null): void {
    const c = this.configuraciones.find((x) => x.id === id);
    if (!c) return;
    this.configuracionId.set(c.id);
    this.elegida.emit({
      configuracionId: c.id,
      marca: this.nombreMarca,
      modelo: this.nombreModelo,
      anio: c.anio,
      motor: c.motor,
    });
  }

  /** Borra lo que depende de lo que cambió. */
  private reiniciar(desde: 'modelo' | 'anio' | 'motor'): void {
    this.error.set(null);
    if (desde === 'modelo') {
      this.modelos.set([]);
      this.modeloId.set(null);
    }
    if (desde === 'modelo' || desde === 'anio') {
      this.anios.set([]);
      this.anio.set(null);
    }
    this.motores.set([]);
    this.configuracionId.set(null);
    this.configuraciones = [];
  }
}
