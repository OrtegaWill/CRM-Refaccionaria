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
import type { ErrorDeApi, ReferenciaCruzada } from '@nucleo/automotriz';
import { Aviso, Boton, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import { Busqueda, ColumnaTabla, Segmentado } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { ListaInv } from '../inventarios/lista-inv';
import { PERMISOS_AUT } from './permisos';
import { ReferenciaFormulario } from './referencia-formulario';

type FiltroTipo = 'todas' | 'equivalente' | 'sustitucion';
type FiltroEstado = 'vigente' | 'retirada' | 'todos';

/**
 * Referencias cruzadas (SPEC-AUT-001 §5.1, FR-AUT-005; BR-AUT-004), con `aut.compatibilidad.revisar`. El número que se
 * busca se normaliza en el servidor y se compara en los dos extremos. Una equivalencia vale en los dos sentidos; en una
 * sustitución el destino sustituye al origen y no al revés. Una referencia errónea no se borra: se retira.
 */
@Component({
  selector: 'app-referencias-cruzadas',
  imports: [Aviso, Boton, Busqueda, Insignia, ListaInv, Segmentado],
  template: `
    <app-lista-inv
      titulo="Referencias cruzadas"
      etiquetaTabla="Referencias cruzadas"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para administrar referencias cruzadas"
      [revision]="revision()"
      [tituloVacio]="hayFiltro() ? 'Ninguna referencia coincide' : 'Todavía no hay referencias'"
      descripcionVacio="Cambia el filtro o registra una referencia."
      varianteVacio="sin-datos"
      elementos="referencias"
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
        Nueva referencia
      </button>
      <div filtros class="herramientas">
        <ui-busqueda
          etiqueta="Buscar por número"
          marcador="Número de origen o de destino"
          [(valor)]="texto"
          (buscar)="buscar()"
          (accion)="buscar()"
        />
        <ui-segmentado
          etiqueta="Tipo de referencia"
          [opciones]="opcionesTipo"
          [valor]="tipo()"
          (valorChange)="tipo.set($event ?? 'todas')"
        />
        <ui-segmentado
          etiqueta="Estado de la referencia"
          [opciones]="opcionesEstado"
          [valor]="estado()"
          (valorChange)="estado.set($event ?? 'vigente')"
        />
      </div>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
    </app-lista-inv>
    <ng-template #celdaTipo let-c>
      @if (c.tipo === 'equivalente') {
        <ui-insignia tono="informacion" texto="Equivalente (ambos sentidos)" />
      } @else {
        <ui-insignia tono="advertencia" texto="Sustitución" />
        <span class="ayuda">{{ c.numeroDestino }} sustituye a {{ c.numeroOrigen }}</span>
      }
    </ng-template>
    <ng-template #celdaAcciones let-c>
      @if (c.origen === 'plataforma') {
        <span class="ayuda" data-solo-lectura>Catálogo de plataforma: solo lectura</span>
      } @else {
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Editar la referencia ' + c.numeroOrigen + ' y ' + c.numeroDestino"
          (click)="editar(c)"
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
            (c.estado === 'vigente' ? 'Retirar' : 'Reactivar') +
            ' la referencia ' +
            c.numeroOrigen +
            ' y ' +
            c.numeroDestino
          "
          (click)="cambiarEstado(c)"
        >
          {{ c.estado === 'vigente' ? 'Retirar' : 'Reactivar' }}
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReferenciasCruzadas {
  private readonly api = inject(AutomotrizServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_AUT.revisar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly texto = signal('');
  private readonly numero = signal('');
  protected readonly tipo = signal<FiltroTipo>('todas');
  protected readonly estado = signal<FiltroEstado>('vigente');
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly opcionesTipo = [
    { valor: 'todas' as FiltroTipo, etiqueta: 'Todas' },
    { valor: 'equivalente' as FiltroTipo, etiqueta: 'Equivalentes' },
    { valor: 'sustitucion' as FiltroTipo, etiqueta: 'Sustituciones' },
  ];
  protected readonly opcionesEstado = [
    { valor: 'vigente' as FiltroEstado, etiqueta: 'Vigentes' },
    { valor: 'retirada' as FiltroEstado, etiqueta: 'Retiradas' },
    { valor: 'todos' as FiltroEstado, etiqueta: 'Todas' },
  ];
  protected readonly hayFiltro = computed(() => !!this.numero() || this.tipo() !== 'todas');
  protected readonly revision = computed(() => `${this.numero()}|${this.tipo()}|${this.estado()}`);

  private readonly celdaTipo =
    viewChild<TemplateRef<{ $implicit: ReferenciaCruzada }>>('celdaTipo');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: ReferenciaCruzada }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<ReferenciaCruzada>[]>(() => [
    { clave: 'numeroOrigen', encabezado: 'Origen', tipo: 'codigo', peso: 2 },
    { clave: 'numeroDestino', encabezado: 'Destino', tipo: 'codigo', peso: 2 },
    { clave: 'tipo', encabezado: 'Tipo', peso: 3, plantilla: this.celdaTipo() },
    { clave: 'fuente', encabezado: 'Fuente', peso: 2, valor: (c) => c.fuente ?? '' },
    { clave: 'nota', encabezado: 'Nota', peso: 2, valor: (c) => c.nota ?? '' },
    {
      clave: 'estado',
      encabezado: 'Estado',
      valor: (c) => (c.estado === 'vigente' ? 'Vigente' : 'Retirada'),
    },
    { clave: 'acciones', encabezado: 'Acciones', peso: 3, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (c: ReferenciaCruzada) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarReferenciasCruzadas({
      ...p,
      numero: this.numero() || undefined,
      tipo: this.tipo() === 'todas' ? null : this.tipo(),
      estado: this.estado(),
    });

  protected buscar(): void {
    this.numero.set(this.texto().trim());
  }

  protected async editar(c: ReferenciaCruzada | null): Promise<void> {
    if (c?.origen === 'plataforma') return;
    const ref = this.superposicion.abrirPanel<boolean, { referencia: ReferenciaCruzada | null }>(
      ReferenciaFormulario,
      { titulo: c ? 'Editar referencia' : 'Nueva referencia', datos: { referencia: c } },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }

  protected async cambiarEstado(c: ReferenciaCruzada): Promise<void> {
    const nuevo = c.estado === 'vigente' ? 'retirada' : 'vigente';
    const si = await confirmar(this.superposicion, {
      titulo: nuevo === 'retirada' ? 'Retirar la referencia' : 'Reactivar la referencia',
      mensaje:
        nuevo === 'retirada'
          ? `¿Retirar la referencia entre ${c.numeroOrigen} y ${c.numeroDestino}? Deja de ampliar las búsquedas; se conserva su historial.`
          : `¿Reactivar la referencia entre ${c.numeroOrigen} y ${c.numeroDestino}?`,
      textoConfirmar: nuevo === 'retirada' ? 'Retirar' : 'Reactivar',
      destructiva: nuevo === 'retirada',
    });
    if (!si) return;
    this.error.set(null);
    const cuerpo = { estado: nuevo as 'vigente' | 'retirada', version: c.version };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarReferenciaCruzada(c.id, cuerpo, k),
    );
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(
      nuevo === 'retirada' ? 'Referencia retirada' : 'Referencia reactivada',
    );
    this.lista()?.recargar();
  }
}
