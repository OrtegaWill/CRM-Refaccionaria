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
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { Aplicacion, ErrorDeApi } from '@nucleo/automotriz';
import { Aviso, Boton, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import { ColumnaTabla, Segmentado } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { describirVehiculo, etiquetaDeValor } from './comun-aut';
import { AplicacionFormulario, DatosDeFormularioDeAplicacion } from './aplicacion-formulario';
import { DialogoDeVehiculo } from './dialogo-de-vehiculo';
import { VehiculoElegido } from './pasos-de-vehiculo';
import { PERMISOS_AUT } from './permisos';
import { RevisionDeAplicacion } from './revision-de-aplicacion';
import { SelectorDeParte } from './selector-de-parte';

type FiltroRevision = 'todas' | 'sinRevisar' | 'revisadas';
type FiltroEstado = 'vigente' | 'retirada' | 'todos';

/**
 * Aplicaciones y su revisión (SPEC-AUT-001 §5.1, FR-AUT-006; BR-AUT-007, §9), con `aut.compatibilidad.revisar`. La
 * lista pide al menos un producto, una parte o un vehículo (lo exige el servidor). «Sin revisar» es la marca «verificar»:
 * revisar la quita, y queda quién y cuándo. Una aplicación errónea no se borra: se retira. Lo que viene del catálogo de
 * plataforma es solo lectura (§9).
 */
@Component({
  selector: 'app-aplicaciones',
  imports: [Aviso, Boton, Insignia, ListaInv, SelectorConcepto, SelectorDeParte, Segmentado],
  template: `
    <app-lista-inv
      titulo="Aplicaciones"
      etiquetaTabla="Aplicaciones"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para revisar compatibilidades"
      [revision]="revision()"
      [habilitada]="hayFiltro()"
      mensajeSinFiltro="Elige un producto, una parte o un vehículo para ver sus aplicaciones."
      tituloVacio="No hay aplicaciones con estos filtros"
      descripcionVacio="Cambia el filtro de revisión o registra una aplicación."
      varianteVacio="sin-resultados"
      elementos="aplicaciones"
      (activar)="editar($event)"
    >
      <button
        encabezado
        uiBoton
        type="button"
        variante="primario"
        data-nueva
        (click)="editar(null)"
      >
        Nueva aplicación
      </button>
      <div filtros class="herramientas">
        <app-selector-concepto
          etiqueta="Producto"
          todos="Todos los productos"
          [(valor)]="conceptoId"
        />
        <app-selector-de-parte todos="Todas las partes" [(valor)]="parteId" />
        <div class="conversion">
          @if (vehiculo(); as v) {
            <ui-insignia tono="informacion" [texto]="'Vehículo: ' + describir(v)" />
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-quitar-vehiculo
              (click)="vehiculo.set(null)"
            >
              Quitar vehículo
            </button>
          } @else {
            <button uiBoton type="button" data-elegir-vehiculo (click)="elegirVehiculo()">
              Elegir vehículo
            </button>
          }
        </div>
        <ui-segmentado
          etiqueta="Revisión"
          [opciones]="opcionesRevision"
          [valor]="revisada()"
          (valorChange)="revisada.set($event ?? 'todas')"
        />
        <ui-segmentado
          etiqueta="Estado de la aplicación"
          [opciones]="opcionesEstado"
          [valor]="estado()"
          (valorChange)="estado.set($event ?? 'vigente')"
        />
      </div>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
    </app-lista-inv>
    <ng-template #celdaEstado let-a>
      @if (a.estado === 'retirada') {
        <ui-insignia tono="neutra" texto="Retirada" />
      } @else if (a.revisada) {
        <ui-insignia tono="correcto" texto="Revisada" />
      } @else {
        <ui-insignia tono="advertencia" texto="Verificar: sin revisar" />
      }
    </ng-template>
    <ng-template #celdaAcciones let-a>
      @if (a.origen === 'plataforma') {
        <span class="ayuda" data-solo-lectura>Catálogo de plataforma: solo lectura</span>
      } @else {
        @if (a.estado === 'vigente' && !a.revisada) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-revisar
            [attr.aria-label]="'Revisar la aplicación de ' + a.parte.numero"
            (click)="revisar(a)"
          >
            Revisar
          </button>
        }
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Editar la aplicación de ' + a.parte.numero"
          (click)="editar(a)"
        >
          Editar
        </button>
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          data-cambiar-estado
          [attr.aria-label]="
            (a.estado === 'vigente' ? 'Retirar' : 'Reactivar') +
            ' la aplicación de ' +
            a.parte.numero
          "
          (click)="cambiarEstado(a)"
        >
          {{ a.estado === 'vigente' ? 'Retirar' : 'Reactivar' }}
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Aplicaciones {
  private readonly api = inject(AutomotrizServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_AUT.revisar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly describir = describirVehiculo;

  protected readonly conceptoId = signal<string | null>(null);
  protected readonly parteId = signal<string | null>(null);
  protected readonly vehiculo = signal<VehiculoElegido | null>(null);
  protected readonly revisada = signal<FiltroRevision>('sinRevisar');
  protected readonly estado = signal<FiltroEstado>('vigente');
  protected readonly error = signal<ErrorDeApi | null>(null);

  protected readonly opcionesRevision = [
    { valor: 'sinRevisar' as FiltroRevision, etiqueta: 'Sin revisar' },
    { valor: 'revisadas' as FiltroRevision, etiqueta: 'Revisadas' },
    { valor: 'todas' as FiltroRevision, etiqueta: 'Todas' },
  ];
  protected readonly opcionesEstado = [
    { valor: 'vigente' as FiltroEstado, etiqueta: 'Vigentes' },
    { valor: 'retirada' as FiltroEstado, etiqueta: 'Retiradas' },
    { valor: 'todos' as FiltroEstado, etiqueta: 'Todas' },
  ];

  protected readonly hayFiltro = computed(
    () => !!this.conceptoId() || !!this.parteId() || this.vehiculo() !== null,
  );
  protected readonly revision = computed(
    () =>
      `${this.conceptoId() ?? ''}|${this.parteId() ?? ''}|${this.vehiculo()?.configuracionId ?? ''}|${this.revisada()}|${this.estado()}`,
  );

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Aplicacion }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: Aplicacion }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<Aplicacion>[]>(() => [
    {
      clave: 'parte',
      encabezado: 'Parte',
      peso: 3,
      valor: (a) => [a.parte.numero, a.parte.descripcion].filter(Boolean).join(' · '),
    },
    {
      clave: 'vehiculo',
      encabezado: 'Vehículo',
      peso: 2,
      valor: (a) => describirVehiculo(a.configuracion),
    },
    {
      clave: 'posicion',
      encabezado: 'Posición',
      peso: 2,
      valor: (a) => etiquetaDeValor(a.posicion),
    },
    { clave: 'lado', encabezado: 'Lado', peso: 2, valor: (a) => etiquetaDeValor(a.lado) },
    { clave: 'fuente', encabezado: 'Fuente', peso: 2, valor: (a) => a.fuente ?? '' },
    { clave: 'estado', encabezado: 'Estado', peso: 4, plantilla: this.celdaEstado() },
    {
      clave: 'revisadaPor',
      encabezado: 'Revisó',
      peso: 2,
      valor: (a) =>
        a.revisada && a.revisadaPor
          ? `${a.revisadaPor.nombre} · ${mostrarFecha(a.revisadaEn)}`
          : '',
    },
    { clave: 'acciones', encabezado: 'Acciones', peso: 6, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (a: Aplicacion) => a.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarAplicaciones({
      ...p,
      conceptoId: this.conceptoId(),
      parteReferenciaId: this.parteId(),
      configuracionId: this.vehiculo()?.configuracionId ?? null,
      revisada: this.revisada() === 'todas' ? null : this.revisada() === 'revisadas',
      estado: this.estado(),
    });

  protected async elegirVehiculo(): Promise<void> {
    const ref = this.superposicion.abrirDialogo<VehiculoElegido, unknown>(DialogoDeVehiculo, {
      titulo: 'Elegir vehículo',
    });
    const v = await firstValueFrom(ref.cerrado);
    if (v) this.vehiculo.set(v);
  }

  protected async editar(a: Aplicacion | null): Promise<void> {
    if (a?.origen === 'plataforma') return;
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeAplicacion>(
      AplicacionFormulario,
      { titulo: a ? 'Editar aplicación' : 'Nueva aplicación', datos: { aplicacion: a } },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }

  protected async revisar(a: Aplicacion): Promise<void> {
    const ref = this.superposicion.abrirDialogo<boolean, { aplicacion: Aplicacion }>(
      RevisionDeAplicacion,
      { titulo: 'Revisar aplicación', datos: { aplicacion: a } },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }

  /** Una aplicación errónea no se borra: se retira, y se puede reactivar (el servidor la devuelve «sin revisar» si cambió). */
  protected async cambiarEstado(a: Aplicacion): Promise<void> {
    const nuevo = a.estado === 'vigente' ? 'retirada' : 'vigente';
    const si = await confirmar(this.superposicion, {
      titulo: nuevo === 'retirada' ? 'Retirar la aplicación' : 'Reactivar la aplicación',
      mensaje:
        nuevo === 'retirada'
          ? `¿Retirar la aplicación de ${a.parte.numero}? Deja de contar para la compatibilidad; se conserva su historial.`
          : `¿Reactivar la aplicación de ${a.parte.numero}?`,
      textoConfirmar: nuevo === 'retirada' ? 'Retirar' : 'Reactivar',
      destructiva: nuevo === 'retirada',
    });
    if (!si) return;
    this.error.set(null);
    const cuerpo = { estado: nuevo as 'vigente' | 'retirada', version: a.version };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarAplicacion(a.id, cuerpo, k),
    );
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(
      nuevo === 'retirada' ? 'Aplicación retirada' : 'Aplicación reactivada',
    );
    this.lista()?.recargar();
  }
}
