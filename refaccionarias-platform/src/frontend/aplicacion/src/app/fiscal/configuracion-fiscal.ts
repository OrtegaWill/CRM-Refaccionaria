import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorDeApi, Preparacion, ResumenDeCatalogos } from '@nucleo/fiscal';
import { FiscalServicio } from '@nucleo/fiscal';
import { Aviso, Boton, EstadoVacio, Esqueleto, Insignia } from '@ui';
import { Pestana, Pestanas } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_FIS } from './permisos';
import { SeccionCertificados } from './seccion-certificados';
import { SeccionClaves } from './seccion-claves';
import { SeccionCorrespondencias } from './seccion-correspondencias';
import { SeccionEmisor } from './seccion-emisor';
import { SeccionProveedor } from './seccion-proveedor';
import { estadoDeVigencia, tonoDeVigencia } from './vigencia';

const DE_EMISOR: Pestana[] = [
  { clave: 'emisor', etiqueta: 'Emisor' },
  { clave: 'certificados', etiqueta: 'Certificados' },
  { clave: 'proveedor', etiqueta: 'Proveedor de timbrado' },
];
const DE_CLAVES: Pestana[] = [
  { clave: 'claves', etiqueta: 'Claves' },
  { clave: 'unidades', etiqueta: 'Unidades' },
  { clave: 'impuestos', etiqueta: 'Impuestos' },
  { clave: 'formas', etiqueta: 'Formas de pago' },
];

/**
 * Configuración fiscal (IT-068, parte 1; SPEC-FIS-001 §6.1 punto 17): lista de preparación, ambiente siempre visible y
 * las secciones que el permiso deja usar. La pestaña «Proveedor de timbrado» (IT-433) guarda la llave del proveedor, solo escritura.
 */
@Component({
  selector: 'app-configuracion-fiscal',
  imports: [
    Aviso,
    Boton,
    EstadoVacio,
    Esqueleto,
    Insignia,
    Pestanas,
    RouterLink,
    SeccionCertificados,
    SeccionClaves,
    SeccionCorrespondencias,
    SeccionEmisor,
    SeccionProveedor,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-configuracion-fiscal">
      <header class="encabezado">
        <h2 id="titulo-configuracion-fiscal">Configuración fiscal</h2>
        @if (preparacion()?.ambiente; as ambiente) {
          <ui-insignia
            data-ambiente
            [tono]="ambiente === 'produccion' ? 'informacion' : 'advertencia'"
            [texto]="etiquetaDeAmbiente()"
          />
        }
      </header>
      @if (enlaces().global || enlaces().cola) {
        <nav class="herramientas" aria-label="Operación fiscal">
          @if (enlaces().global) {
            <a class="enlace-accion" routerLink="/administracion/factura-global">Factura global</a>
          }
          @if (enlaces().cola) {
            <a class="enlace-accion" routerLink="/administracion/cola-fiscal">Cola y pendientes</a>
          }
        </nav>
      }
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para configurar la facturación">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else if (pestanas().length) {
        @if (cargando()) {
          <ui-esqueleto />
        } @else if (error(); as e) {
          <ui-aviso tono="peligro" data-error-preparacion>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else if (preparacion(); as p) {
          @if (p.lista) {
            <ui-aviso tono="correcto" data-lista>La configuración está completa.</ui-aviso>
          } @else {
            <ui-aviso tono="advertencia" titulo="Todavía no se puede facturar" data-faltantes>
              <ul>
                @for (f of p.faltantes; track f.codigo) {
                  <li>{{ f.mensaje }}</li>
                }
              </ul>
            </ui-aviso>
          }
          @if (avisoDeCertificado(); as a) {
            <ui-aviso [tono]="a.tono" data-vence>{{ a.texto }}</ui-aviso>
          }
          @if (p.cola.detenida) {
            <ui-aviso tono="peligro" data-cola>
              La cola de timbrado está detenida. {{ p.cola.motivo }}
            </ui-aviso>
          }
        }
        @if (catalogos(); as c) {
          <p class="ayuda" data-catalogos>
            Catálogos del SAT publicados el {{ c.publicadoEn }} ({{ c.nombreArchivo }}).
          </p>
        } @else if (errorDeCatalogos(); as e) {
          <ui-aviso tono="advertencia" data-error-catalogos>{{ e.mensaje }}</ui-aviso>
        }
        <ui-pestanas
          etiqueta="Secciones de la configuración fiscal"
          activacion="manual"
          [pestanas]="pestanas()"
          [activa]="activa()"
          (activaChange)="elegida.set($event)"
        >
          @switch (activa()) {
            @case ('emisor') {
              <app-seccion-emisor (cambio)="cargar(true)" />
            }
            @case ('certificados') {
              <app-seccion-certificados
                [diasDeAlerta]="preparacion()?.certificadoAlertaDias"
                (cambio)="cargar(true)"
              />
            }
            @case ('proveedor') {
              <app-seccion-proveedor (cambio)="cargar(true)" />
            }
            @case ('claves') {
              <app-seccion-claves />
            }
            @case ('unidades') {
              <app-seccion-correspondencias tipo="unidades" (cambio)="cargar(true)" />
            }
            @case ('impuestos') {
              <app-seccion-correspondencias tipo="impuestos" (cambio)="cargar(true)" />
            }
            @case ('formas') {
              <app-seccion-correspondencias tipo="formas" (cambio)="cargar(true)" />
            }
          }
        </ui-pestanas>
      }
    </section>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfiguracionFiscal {
  protected readonly enlaces = computed(() => {
    return {
      global: tienePermiso(this.sesion.permisos(), PERMISOS_FIS.global),
      cola: tienePermiso(this.sesion.permisos(), PERMISOS_FIS.consultar),
    };
  });
  private readonly api = inject(FiscalServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);

  protected readonly pestanas = computed(() => {
    const p = this.sesion.permisos();
    return [
      ...(tienePermiso(p, PERMISOS_FIS.emisor) ? DE_EMISOR : []),
      ...(tienePermiso(p, PERMISOS_FIS.claves) ? DE_CLAVES : []),
    ];
  });
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && this.pestanas().length === 0,
  );
  protected readonly elegida = signal<string | null>(null);
  protected readonly activa = computed(() => this.elegida() ?? this.pestanas()[0]?.clave ?? null);

  protected readonly preparacion = signal<Preparacion | null>(null);
  protected readonly catalogos = signal<ResumenDeCatalogos | null>(null);
  protected readonly errorDeCatalogos = signal<ErrorDeApi | null>(null);
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly etiquetaDeAmbiente = computed(() => {
    const a = this.preparacion()?.ambiente;
    if (a === 'produccion') return 'Producción';
    return a === 'pruebas' ? 'Pruebas: sin validez fiscal' : 'Simulado: sin validez fiscal';
  });
  protected readonly avisoDeCertificado = computed(() => {
    const hasta = this.preparacion()?.certificadoVence;
    if (!hasta) return null;
    const v = estadoDeVigencia(hasta, Date.now(), this.preparacion()?.certificadoAlertaDias);
    if (v.estado === 'vigente') return null;
    return {
      tono: tonoDeVigencia(v),
      texto:
        v.estado === 'vencido'
          ? `El certificado venció el ${mostrarFecha(hasta)}.`
          : `El certificado vence en ${v.dias} días (${mostrarFecha(hasta)}). Aviso de ${v.aviso} días.`,
    };
  });
  private consulta = 0;

  constructor() {
    effect(() => {
      if (this.pestanas().length) untracked(() => void this.cargar());
    });
  }

  /** `silencioso`: refresca tras guardar, sin tapar la sección en la que se trabaja. */
  protected async cargar(silencioso = false): Promise<void> {
    const mia = ++this.consulta;
    if (!silencioso) this.cargando.set(true);
    this.error.set(null);
    const [p, c] = await Promise.all([
      this.api.obtenerPreparacion(),
      this.api.resumenDeCatalogos(),
    ]);
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (p.ok) this.preparacion.set(p.valor);
    else this.error.set(p.error);
    this.catalogos.set(c.ok ? c.valor : null);
    this.errorDeCatalogos.set(c.ok ? null : c.error);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
