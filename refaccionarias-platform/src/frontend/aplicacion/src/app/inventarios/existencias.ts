import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Saldo } from '@nucleo/inventarios';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { Busqueda, ColumnaTabla } from '@ui/pesados';
import { esMenor } from '@nucleo/comun/decimal';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, costoUnitario } from './comun-inv';
import { Kardex } from './kardex';
import { ListaInv } from './lista-inv';
import { IndicadoresExistencias } from './indicadores-existencias';
import { MovimientoFormulario } from './movimiento-formulario';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

/**
 * Existencias por producto y almacén (IT-030; SPEC-INV-001 §5.1, FR-INV-005): existencia, reservado, disponible y en
 * tránsito. Es una consulta: **ninguna celda se edita** (BR-INV-002); un cambio se hace con un movimiento nuevo, desde
 * el botón «Registrar movimiento», o con un ajuste, un conteo o un traspaso. El costo promedio solo aparece con
 * `cat.costo.consultar` (columna ausente sin él). Una existencia negativa se señala.
 */
@Component({
  selector: 'app-existencias',
  imports: [Boton, Busqueda, IndicadoresExistencias, Insignia, ListaInv, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Existencias"
      etiquetaTabla="Existencias"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar las existencias"
      [revision]="revision()"
      [tituloVacio]="hayFiltro() ? 'Ningún producto coincide' : 'Todavía no hay existencias'"
      [descripcionVacio]="
        hayFiltro()
          ? 'Cambia la búsqueda o el almacén.'
          : 'Las existencias nacen con la existencia inicial, una compra o un ajuste.'
      "
      varianteVacio="sin-datos"
      elementos="saldos"
      (activar)="kardex($event)"
    >
      <app-indicadores-existencias indicadores />
      <div filtros class="herramientas">
        <ui-busqueda
          etiqueta="Buscar producto"
          marcador="Código o nombre"
          tamano="principal"
          [(valor)]="texto"
          (buscar)="buscar()"
          (accion)="buscar()"
        />
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-solo-con-existencia
            [checked]="soloConExistencia()"
            (change)="soloConExistencia.set($any($event.target).checked)"
          />
          Solo con existencia
        </label>
      </div>
    </app-lista-inv>
    <ng-template #celdaExistencia let-s>
      {{ cant(s.existencia) }}
      @if (negativa(s.existencia)) {
        <ui-insignia tono="peligro" texto="Negativa" />
      }
    </ng-template>
    <ng-template #celdaAlmacen let-s>{{ almacenes.nombre(s.almacenId) }}</ng-template>
    <ng-template #celdaAcciones let-s>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Kardex de ' + s.nombre"
        (click)="kardex(s)"
      >
        Kardex
      </button>
      @if (puedeRegistrar()) {
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Registrar movimiento de ' + s.nombre"
          (click)="movimiento(s)"
        >
          Registrar movimiento
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Existencias {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeRegistrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.registrar),
  );
  /** El costo se muestra y se pide solo con este permiso. */
  protected readonly puedeCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );

  protected readonly texto = signal('');
  private readonly q = signal('');
  protected readonly almacen = signal<string | null>('');
  protected readonly soloConExistencia = signal(false);
  protected readonly hayFiltro = computed(
    () => !!this.q() || !!this.almacen() || this.soloConExistencia(),
  );
  protected readonly revision = computed(
    () => `${this.q()}|${this.almacen() ?? ''}|${this.soloConExistencia()}`,
  );

  private readonly celdaExistencia =
    viewChild<TemplateRef<{ $implicit: Saldo }>>('celdaExistencia');
  private readonly celdaAlmacen = viewChild<TemplateRef<{ $implicit: Saldo }>>('celdaAlmacen');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Saldo }>>('celdaAcciones');
  protected cant = cantidad;
  protected negativa = (n: number) => esMenor(n, 0);

  protected readonly columnas = computed<ColumnaTabla<Saldo>[]>(() => [
    { clave: 'codigo', encabezado: 'Código', tipo: 'codigo' },
    { clave: 'nombre', encabezado: 'Producto', peso: 4, minimo: 3 },
    {
      clave: 'almacen',
      encabezado: 'Almacén',
      peso: 2,
      minimo: 3,
      plantilla: this.celdaAlmacen(),
    },
    {
      clave: 'existencia',
      encabezado: 'Existencia',
      tipo: 'cifra',
      peso: 2,
      // D11 (IT-871): con una existencia negativa la celda lleva la cifra y la insignia «Negativa»; no se corta.
      minimo: 3,
      plantilla: this.celdaExistencia(),
    },
    {
      clave: 'reservado',
      encabezado: 'Reservado',
      tipo: 'cifra',
      valor: (s) => cantidad(s.reservado),
    },
    {
      clave: 'disponible',
      encabezado: 'Disponible',
      tipo: 'cifra',
      valor: (s) => cantidad(s.disponible),
    },
    {
      clave: 'enTransito',
      encabezado: 'En tránsito',
      tipo: 'cifra',
      valor: (s) => cantidad(s.enTransito),
    },
    // La columna del costo no existe sin el permiso: nada del costo llega a la pantalla.
    ...(this.puedeCosto()
      ? [
          {
            clave: 'costoPromedio',
            encabezado: 'Costo promedio',
            minimo: 3,
            tipo: 'cifra' as const,
            valor: (s: Saldo) => costoUnitario(s.costoPromedio),
          },
        ]
      : []),
    {
      clave: 'acciones',
      encabezado: 'Acciones',
      peso: 3,
      minimo: 6,
      plantilla: this.celdaAcciones(),
    },
  ]);
  protected readonly claveFila = (s: Saldo) => `${s.conceptoId}|${s.almacenId}`;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarSaldos({
      ...p,
      q: this.q() || undefined,
      almacenId: this.almacen() || null,
      soloConExistencia: this.soloConExistencia(),
    });

  protected buscar(): void {
    this.q.set(this.texto().trim());
  }

  protected async kardex(saldo: Saldo): Promise<void> {
    const ref = this.superposicion.abrirPanel<void, { saldo: Saldo }>(Kardex, {
      titulo: `Kardex de ${saldo.nombre}`,
      datos: { saldo },
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
  }

  /** Un movimiento nuevo: la existencia nunca se escribe, se compensa con un documento (BR-INV-001). */
  protected async movimiento(saldo: Saldo): Promise<void> {
    if (!this.puedeRegistrar()) return;
    const ref = this.superposicion.abrirPanel<boolean, { saldo: Saldo }>(MovimientoFormulario, {
      titulo: 'Registrar movimiento',
      datos: { saldo },
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
