import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { importe } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { ETIQUETA_DE_ESTADO, ETIQUETA_DE_TIPO, TONO_DE_ESTADO } from './documento-proveedor-comun';
import { DocumentoProveedorDetalle } from './documento-proveedor-detalle';
import { DocumentoProveedorFormulario } from './documento-proveedor-formulario';
import { DocumentosProveedorServicio } from './documento-proveedor.servicio';
import type {
  DocumentoProveedor,
  EstadoDeDocumento,
  TipoDeDocumento,
} from './documento-proveedor.servicio';
import { PERMISOS_COM } from './permisos';

const TIPOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_TIPO) as TipoDeDocumento[]).map((t) => ({
    valor: t,
    etiqueta: ETIQUETA_DE_TIPO[t],
  })),
];
const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_ESTADO) as EstadoDeDocumento[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_ESTADO[e],
  })),
];

/**
 * Documentos del proveedor (IT-470; SPEC-COM-002 §5.4, US-COM-017): lista con filtros de tipo y estado, alta de factura o
 * nota de crédito y detalle. Ver pide `com.documento_proveedor.registrar` o `fin.cxp.administrar`; registrar y cancelar, el
 * primero. El servidor omite los importes de referencia y la diferencia sin `cat.costo.consultar`.
 */
@Component({
  selector: 'app-documentos-proveedor',
  imports: [Boton, Insignia, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Documentos del proveedor"
      etiquetaTabla="Documentos del proveedor"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver los documentos del proveedor"
      [revision]="tipo() + '|' + estado()"
      tituloVacio="No hay documentos con ese filtro"
      descripcionVacio="La factura liga recepciones y la nota de crédito liga devoluciones del mismo proveedor."
      elementos="documentos"
      (activar)="ver($event)"
    >
      @if (puedeRegistrar()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
          Registrar documento
        </button>
      }
      <div filtros class="herramientas">
        <ui-selector etiqueta="Tipo" [opciones]="tipos" [(valor)]="tipo" />
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-d>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver documento ' + d.folioProveedor"
        (click)="ver(d)"
      >
        {{ d.folioProveedor }}
      </button>
    </ng-template>
    <ng-template #celdaEstado let-d>
      <ui-insignia [tono]="tono(d.estado)" [texto]="etiqueta(d.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DocumentosProveedor {
  private readonly api = inject(DocumentosProveedorServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() => {
    const p = this.sesion.permisos();
    return (
      tienePermiso(p, PERMISOS_COM.documentoProveedor) ||
      tienePermiso(p, PERMISOS_COM.cuentasPorPagar)
    );
  });
  protected readonly puedeRegistrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.documentoProveedor),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly tipos = TIPOS;
  protected readonly estados = ESTADOS;
  protected readonly tipo = signal<string | null>('');
  protected readonly estado = signal<string | null>('');
  protected etiqueta = (e: EstadoDeDocumento) => ETIQUETA_DE_ESTADO[e];
  protected tono = (e: EstadoDeDocumento) => TONO_DE_ESTADO[e];

  private readonly celdaFolio =
    viewChild<TemplateRef<{ $implicit: DocumentoProveedor }>>('celdaFolio');
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: DocumentoProveedor }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<DocumentoProveedor>[]>(() => [
    {
      clave: 'folio',
      encabezado: 'Folio del proveedor',
      tipo: 'codigo',
      plantilla: this.celdaFolio(),
    },
    { clave: 'tipo', encabezado: 'Tipo', valor: (d) => ETIQUETA_DE_TIPO[d.tipo] },
    { clave: 'proveedor', encabezado: 'Proveedor', peso: 2, valor: (d) => d.proveedor.nombre },
    { clave: 'fecha', encabezado: 'Fecha', valor: (d) => d.fechaDocumento },
    { clave: 'total', encabezado: 'Total', tipo: 'cifra', valor: (d) => importe(d.total) },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'creadoEn', encabezado: 'Registrado', valor: (d) => mostrarFecha(d.creadoEn) },
  ]);
  protected readonly claveFila = (d: DocumentoProveedor) => d.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({ ...p, tipo: this.tipo() || null, estado: this.estado() || null });

  protected nuevo(): void {
    if (!this.puedeRegistrar()) return;
    this.superposicion.abrirPanel<DocumentoProveedor | false>(DocumentoProveedorFormulario, {
      titulo: 'Registrar documento del proveedor',
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }

  protected ver(d: DocumentoProveedor): void {
    this.superposicion.abrirPanel<boolean, { id: string }>(DocumentoProveedorDetalle, {
      titulo: `Documento ${d.folioProveedor}`,
      datos: { id: d.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }
}
