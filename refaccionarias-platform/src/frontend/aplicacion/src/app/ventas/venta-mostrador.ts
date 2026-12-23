import { ENTORNO } from '@nucleo/configuracion/entorno';
import { FinanzasServicio } from '@nucleo/finanzas';
import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CatalogoServicio } from '@nucleo/catalogo';
import { AtajosServicio, SesionServicio, tienePermiso } from '@nucleo';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { formatearCantidad, leerDecimal, esMayor, restar, sumar } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { MENSAJE_COMA, formatearImporte } from '@nucleo/comun/importe';
import {
  PosServicio,
  cobrosDeOtraPestana,
  cobrosSinResolver,
  diarioDisponible,
  duenoDeEstaPestana,
  pestanaViva,
} from '@nucleo/pos';
import { AVISO_SIN_PESTANA, pestanaDisponible } from '@nucleo/comun/operacion-con-diario';
import type { EntradaDeDiario } from '@nucleo/pos';
import type { DatosDeVentaEnEspera, ErrorDeApi, Turno, VentaEnEspera } from '@nucleo/pos';
import { abrirAplicarAnticipo } from './aplicar-anticipo-dialogo';
import {
  BUSCADOR_DE_MOSTRADOR,
  CotizacionesServicio,
  ENTERO_QUE_PARECE_CODIGO,
  EntradaDeTicket,
  MENSAJE_CANTIDAD_QUE_PARECE_CODIGO,
  MENSAJES_COTIZACION,
  VentasServicio,
} from '@nucleo/ventas';
import type {
  CalculoDePrecios,
  CrearCotizacionPeticion,
  EditarCotizacionPeticion,
  LineaConFaltante,
  ResultadoDeMostrador,
} from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
  Tecla,
  Campo,
} from '@ui';
import { Busqueda } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { capturaDeLaSesion } from '../inventarios/captura-sesion';
import {
  AltaUrgente,
  PERMISO_ALTA_URGENTE,
  type DatosDeAltaNormal,
  type DatosDeAltaUrgenteEnDialogo,
  type ResultadoDeAltaUrgente,
} from '../catalogo/alta-urgente';
import { ConceptoFormulario } from '../catalogo/concepto-formulario';
import type { DatosDeFormularioDeConcepto } from '../catalogo/concepto-formulario';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import { crearBuscador } from './buscadores';
import { DialogoDePrecio } from './venta-mostrador-precio';
import type { DatosDeConsultaDePrecio } from './venta-mostrador-precio';
import {
  AvisoConversion,
  DatosDelAvisoDeConversion,
  DecisionDeConversion,
} from './aviso-conversion';
import { CarritoDeVenta, LineaCapturada } from './carrito';
import { descargarPdfDeCotizacion, prepararConversion } from './cotizacion-flujo';
import { ColaDeLectura } from './cola-de-lectura';
import { ControladorDeCobro, TEXTOS_DE_RECUPERACION, claseDeEntrada } from './cobro';
import { CreditoDelCliente } from './credito-venta';
import { AVISO_SIN_SERVIDOR, CobroDialogo, DatosDelDialogoDeCobro } from './cobro-dialogo';
import { abrirComprobante } from './comprobante';
import {
  DatosDeAjuste,
  DatosDeFaltantes,
  DecisionesDeFaltante,
  DialogoDeAjuste,
  DialogoDeCliente,
  DialogoDeEspera,
  DialogoDeFaltantes,
  ResultadoDeAjuste,
  ResultadoDeCliente,
} from './dialogos-venta';
import { EnvioSinRespuesta } from './envio-sin-respuesta';
import { PERMISOS_VEN } from './permisos';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { PERMISOS_REP } from '../reportes/permisos';
import { ReportesServicio } from '@nucleo/reportes';
import { UnidadDeCotizacion } from './unidad-de-cotizacion';

const CODIGO_DESACTUALIZADO = 'ven.calculo.desactualizado';
const CODIGO_FALTANTE = 'BR-VEN-003';
/** Doble clic repetido sobre el mismo resultado dentro de este tiempo: se agrega una sola vez (diseño 2026-12). */
const ESPERA_ENTRE_DOBLE_CLIC_MS = 800;

/** Cuántos de los más vendidos se ven al abrir la pantalla, y de cuántos días hacia atrás (el reporte admite hasta 93). */
const CUANTOS_MAS_VENDIDOS = 20;
const DIAS_DE_MAS_VENDIDOS = 90;

/** Los 422 de la unidad en la venta (SPEC-VEN-004 §5): se corrigen en el selector. */
const CODIGOS_DE_UNIDAD: ReadonlySet<string> = new Set([
  'ven.unidad.requerida',
  'ven.unidad.no_es_del_cliente',
  'ven.unidad.inactiva',
]);
const CORRIGE_LAS_CANTIDADES = 'Corrige las cantidades marcadas antes de continuar.';
/** La acción del 428 de crédito sin disponible o con vencido (SPEC-FIN-001 §5.1). */
const ACCION_EXCEDENTE_DE_CREDITO = 'fin.credito.autorizar_excedente';

/**
 * Venta de mostrador (IT-033; SPEC-VEN-001 §6.1 y SPEC-POS-001 §5.1; diseno-interfaz §6 y §7): una sola pantalla con lector y
 * teclado. `F2` busca, Enter agrega el primer resultado, `F3` elige cliente, `F4` consulta precio, `F8` deja la venta en espera, `F9` cobra y `Alt+G` guarda la cotización.
 *
 * - **La pantalla no decide dinero** (criterio 2): todo importe que se ve y el `totalEsperado` salen del cálculo del
 *   servidor; si el servidor rechaza el total (422 `ven.calculo.desactualizado`) se explica la diferencia y se muestra el
 *   cálculo nuevo.
 * - **Respuesta perdida al cobrar** (criterio 3): el envío queda congelado, la pantalla no deja editar y solo ofrece repetir
 *   ese mismo envío o consultar si se registró; al recargar, el diario local lo recupera por su identificador.
 * - **Una venta a medias no pasa a otra persona** (criterio 9): al salir la sesión o entrar otra persona se borra; si solo
 *   venció la sesión de la misma persona, la pantalla y lo capturado se conservan.
 * - La búsqueda es un punto de extensión: sin palabras de ningún giro aquí.
 */
@Component({
  selector: 'app-venta-mostrador',
  imports: [
    Aviso,
    Boton,
    Busqueda,
    Campo,
    EnvioSinRespuesta,
    EstadoVacio,
    Insignia,
    RouterLink,
    Tecla,
    UnidadDeCotizacion,
  ],
  providers: [],
  template: `
    <section class="pagina venta" aria-labelledby="titulo-venta">
      <h2 id="titulo-venta" class="solo-lector">Venta de mostrador</h2>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para vender">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (avisoDeTurno(); as a) {
          <ui-aviso tono="advertencia" data-aviso-turno>
            {{ a }}
            <a routerLink="/caja">Ir a Caja</a>
            <button uiBoton type="button" (click)="revisarTurno()">Revisar de nuevo</button>
          </ui-aviso>
        }
        @if (puedeCobrar() && !conexion.puedeCobrar()) {
          <ui-aviso tono="peligro" data-sin-servidor>{{ avisoSinServidor }}</ui-aviso>
        }
        @if (puedeCobrar() && errorDeTurno(); as e) {
          <ui-aviso tono="advertencia" data-error-turno>
            No se pudo comprobar tu turno de caja. {{ e.mensaje }}
            <button uiBoton type="button" (click)="revisarTurno()">Revisar de nuevo</button>
          </ui-aviso>
        }
        @if (avisoDeRecuperacion(); as a) {
          <ui-aviso tono="informacion" data-recuperacion>{{ a }}</ui-aviso>
        }
        @if (!diario()) {
          <ui-aviso tono="advertencia" data-sin-diario>
            Este navegador no puede guardar el diario de cobros: no se puede cobrar hasta que haya
            espacio. Libera espacio de almacenamiento.
            <button uiBoton type="button" (click)="revisarDiario()">Comprobar de nuevo</button>
          </ui-aviso>
        }
        @if (sinPestana()) {
          <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
        }
        @if (cobroEnOtraPestana()) {
          <ui-aviso tono="informacion" data-otra-pestana>
            Otra pestaña tiene un cobro en curso. Termínalo allá antes de cobrar aquí.
          </ui-aviso>
        }
        <app-envio-sin-respuesta
          [controlador]="controlador"
          (resuelta)="alResolverAnterior($event)"
        />
        @if (diferenciaDeTotal(); as d) {
          <ui-aviso tono="advertencia" titulo="El total cambió" data-diferencia>
            El total era {{ importe(d.antes) }} y ahora es {{ importe(d.despues) }}. Revisa el
            ticket y vuelve a cobrar.
          </ui-aviso>
        }
        @if (carrito.origen(); as o) {
          <ui-aviso tono="informacion" data-origen-cotizacion>
            {{
              o.modo === 'conversion' ? 'Venta desde la cotización' : 'Corrigiendo la cotización'
            }}
            <code>{{ o.folio }}</code>.
            @if (o.modo === 'conversion') {
              Los precios y descuentos de sus líneas son los de la cotización, calculados por el
              servidor.
            } @else {
              Al guardar, todo se recalcula a los precios de hoy.
            }
          </ui-aviso>
        }
        @if (carrito.contexto(); as x) {
          <ui-aviso tono="informacion" data-contexto-de-busqueda>
            Contexto de la búsqueda: {{ x.texto }}
          </ui-aviso>
        }
        @if (cotizacionGuardada(); as c) {
          <ui-aviso tono="correcto" data-cotizacion-guardada>
            Cotización guardada: folio <code>{{ c.folio }}</code>.
            <button uiBoton type="button" data-pdf-cotizacion (click)="descargarPdf(c)">
              Descargar PDF
            </button>
          </ui-aviso>
        }
        @if (ultima(); as u) {
          <ui-aviso tono="correcto" data-ultima-venta>
            @if (u.cobro) {
              Cobro de un documento registrado<span>.</span>
            } @else {
              {{
                u.credito
                  ? 'Venta a crédito'
                  : u.pendiente
                    ? 'Documento pendiente de cobro'
                    : 'Última venta'
              }}: folio
              <code>{{ u.folio }}</code>
              @if (u.cambio !== undefined && esMayor(u.cambio, 0)) {
                · cambio {{ importe(u.cambio) }}
              }
              <span>.</span>
            }
            <button uiBoton type="button" data-reimprimir (click)="imprimirUltima()">
              {{ yaImpreso(u.documentoId) ? 'Reimprimir comprobante' : 'Imprimir comprobante' }}
            </button>
          </ui-aviso>
        }

        <div class="mostrador">
          <div class="columna">
            <ui-busqueda
              etiqueta="Buscar producto"
              marcador="Código de barras, número de parte o texto"
              tamano="principal"
              atajo="F2"
              [retardo]="250"
              [deshabilitado]="carrito.congelado() && !guardandoCotizacion()"
              [(valor)]="texto"
              (buscar)="alEscribir($event)"
              (accion)="alPulsarEnter($event)"
              (keydown)="alMoverMarca($event)"
            />
            @if (errorDeBusqueda(); as e) {
              <ui-aviso tono="peligro" data-error-busqueda>{{ e.mensaje }}</ui-aviso>
            }
            @if (noAgregados().length > 0) {
              <ui-aviso tono="advertencia" data-no-agregados>
                No se agregó lo leído mientras se guardaba la cotización:
                {{ noAgregados().join(', ') }}. Vuelve a leerlo.
              </ui-aviso>
            }
            @if (cola.lecturas().length > 0) {
              <section
                class="lecturas"
                aria-live="polite"
                aria-label="Códigos leídos"
                data-lecturas
              >
                <ul class="resultados">
                  @for (l of cola.lecturas(); track l.id) {
                    <li [attr.data-lectura]="l.id" [attr.data-estado]="l.estado">
                      <span>
                        <code>{{ l.codigo }}</code>
                        @switch (l.estado) {
                          @case ('esperando') {
                            Buscando…
                          }
                          @case ('sin-resultados') {
                            No hay resultados para este código. No se agregó nada.
                          }
                          @case ('error') {
                            {{ l.error?.mensaje }} No se agregó; reintenta.
                          }
                          @case ('varios') {
                            Hay varios resultados: elige cuál agregar.
                          }
                        }
                      </span>
                      <span class="fila-acciones">
                        @if (l.estado === 'varios') {
                          @for (r of l.resultados; track r.conceptoId) {
                            <button
                              uiBoton
                              type="button"
                              data-elegir-lectura
                              [attr.aria-label]="'Agregar ' + r.nombre"
                              (click)="cola.elegir(l.id, r); volverABusqueda()"
                            >
                              {{ r.codigo }} · {{ r.nombre }}
                            </button>
                          }
                        }
                        @if (l.estado === 'sin-resultados' && puedeDarDeAlta()) {
                          <button
                            uiBoton
                            type="button"
                            data-alta-urgente
                            [attr.aria-label]="'Dar de alta ' + l.codigo"
                            (click)="darDeAlta(l.codigo, l.id)"
                          >
                            Dar de alta <kbd uiTecla>Alt+A</kbd>
                          </button>
                        }
                        @if (l.estado === 'error' || l.estado === 'sin-resultados') {
                          <button
                            uiBoton
                            type="button"
                            data-reintentar-lectura
                            [attr.aria-label]="'Reintentar ' + l.codigo"
                            (click)="cola.reintentar(l.id); volverABusqueda()"
                          >
                            Reintentar
                          </button>
                        }
                        @if (l.estado !== 'esperando') {
                          <button
                            uiBoton
                            type="button"
                            variante="fantasma"
                            data-descartar-lectura
                            [attr.aria-label]="'Descartar ' + l.codigo"
                            (click)="cola.descartar(l.id); volverABusqueda()"
                          >
                            Descartar
                          </button>
                        }
                      </span>
                    </li>
                  }
                </ul>
              </section>
            }
            @if (sinResultados()) {
              <ui-estado-vacio
                variante="sin-resultados"
                [titulo]="'No hay resultados para «' + sinResultados() + '»'"
                descripcion="Revisa el código o busca por una parte del nombre."
              >
                <button uiBoton accion type="button" (click)="buscarOtro()">
                  Buscar otra cosa
                </button>
                @if (puedeDarDeAlta()) {
                  <button
                    uiBoton
                    accion
                    type="button"
                    data-alta-urgente
                    (click)="darDeAltaLoNoEncontrado()"
                  >
                    Dar de alta <kbd uiTecla>Alt+A</kbd>
                  </button>
                }
              </ui-estado-vacio>
            }
            @if (resultados().length > 0) {
              <div class="marco-resultados">
                @if (enMasVendidos()) {
                  <p class="titulo-resultados" data-mas-vendidos>
                    Los más vendidos de los últimos {{ diasDeMasVendidos }} días
                  </p>
                }
                <div class="desplaza-resultados" (pointerdown)="alApuntar($event)">
                  <table
                    class="tabla-resultados"
                    data-resultados
                    aria-label="Resultados de la búsqueda"
                  >
                    <thead>
                      <tr>
                        <th scope="col">Código</th>
                        <th scope="col">Descripción</th>
                        @if (conExistencia()) {
                          <th scope="col" class="cifra">Existencia</th>
                        }
                        @if (conPrecio()) {
                          <th scope="col" class="cifra">Precio</th>
                        }
                        <th scope="col"><span class="solo-lector">Acción</span></th>
                      </tr>
                    </thead>
                    <tbody>
                      @for (r of resultados(); track r.conceptoId) {
                        <tr
                          [attr.data-resultado]="r.conceptoId"
                          (dblclick)="alDobleClicResultado($event, r)"
                          (click)="alTocarResultado($event, r)"
                          [class.marcada]="marcada() === r.conceptoId"
                          [attr.aria-current]="marcada() === r.conceptoId ? 'true' : null"
                        >
                          <td>
                            <code>{{ r.codigo }}</code>
                          </td>
                          <td class="descripcion-resultado">
                            <span class="nombre-resultado">{{ r.nombre }}</span>
                            @if (r.nota) {
                              <span class="nota">{{ r.nota }}</span>
                            }
                          </td>
                          @if (conExistencia()) {
                            <td
                              class="cifra existencia"
                              [class.sin-existencia]="
                                r.existencia !== undefined && !esMayor(r.existencia, 0)
                              "
                            >
                              {{ r.existencia !== undefined ? cantidad(r.existencia) : '' }}
                            </td>
                          }
                          @if (conPrecio()) {
                            <td class="cifra precio" data-precio-resultado>
                              {{ r.precio !== undefined ? importe(r.precio) : '' }}
                            </td>
                          }
                          <td class="accion">
                            <button
                              uiBoton
                              type="button"
                              tamano="compacto"
                              [disabled]="carrito.congelado()"
                              [attr.aria-label]="'Agregar ' + r.nombre"
                              (click)="agregar(r)"
                            >
                              Agregar
                            </button>
                          </td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
                <p class="pista" data-pista-resultados>
                  ↑↓ marca una fila · Enter o doble clic agrega · F4 consulta el precio
                </p>
                <p class="solo-lector" aria-live="polite" data-marcada-anunciada>
                  {{ marcadaAnunciada() }}
                </p>
              </div>
            }
          </div>

          <!-- Celular: el ticket es una hoja que sube desde abajo; esta barra dice cuánto lleva y la abre. -->
          <button
            type="button"
            class="barra-ticket"
            data-barra-ticket
            [attr.aria-expanded]="ticketAbierto()"
            (click)="ticketAbierto.set(true)"
          >
            <span class="resumen">
              <span>{{ resumenDelTicket() }}</span>
              <span class="total-barra">{{
                totales() ? importe(totales()!.total) : importe(0)
              }}</span>
            </span>
            <span>Ver ticket ▴</span>
          </button>
          <aside class="ticket" [class.abierto]="ticketAbierto()" aria-labelledby="titulo-ticket">
            <div class="ticket-cabecera">
              <h3 id="titulo-ticket">Ticket</h3>
              <span class="fila-acciones">
                <button
                  uiBoton
                  type="button"
                  tamano="compacto"
                  data-espera
                  [disabled]="
                    (!carrito.hayCaptura() && !cola.ocupada()) ||
                    carrito.congelado() ||
                    hayCantidadInvalida()
                  "
                  [attr.aria-describedby]="hayCantidadInvalida() ? 'motivo-en-espera' : null"
                  (click)="guardarEnEspera()"
                >
                  En espera <kbd uiTecla>F8</kbd>
                </button>
                <button
                  uiBoton
                  type="button"
                  tamano="compacto"
                  variante="fantasma"
                  data-en-espera
                  (click)="verEnEspera()"
                >
                  Ventas en espera <kbd uiTecla>Alt+E</kbd>
                </button>
                <button
                  uiBoton
                  type="button"
                  tamano="compacto"
                  variante="fantasma"
                  class="cerrar-ticket"
                  data-cerrar-ticket
                  aria-label="Cerrar ticket"
                  (click)="ticketAbierto.set(false)"
                >
                  ✕
                </button>
              </span>
            </div>
            <div class="tarjeta-cliente" data-tarjeta-cliente>
              <button
                uiBoton
                type="button"
                tamano="compacto"
                data-cliente
                [disabled]="carrito.congelado()"
                (click)="elegirCliente()"
              >
                <svg class="icono-cliente" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
                  <circle cx="12" cy="8" r="4" />
                  <path d="M4 21a8 8 0 0 1 16 0" />
                </svg>
                <span class="nombre-cliente">{{
                  carrito.cliente()?.nombre ?? 'Público en general'
                }}</span>
                <kbd uiTecla>F3</kbd>
              </button>
              @if (resumenDeCredito(); as rc) {
                <span class="resumen-credito" [attr.data-tono]="rc.tono" data-credito-resumen>{{
                  rc.texto
                }}</span>
              }
            </div>
            <div class="ticket-cuerpo" data-ticket-cuerpo>
              @if (carrito.lineas().length === 0) {
                <p class="texto" data-ticket-vacio>
                  Escanea o escribe un código y pulsa Enter para agregar el primer resultado.
                </p>
              } @else {
                <ul class="lineas" data-lineas>
                  @for (l of carrito.lineas(); track l.lineaId) {
                    <li class="linea" [attr.data-linea]="l.lineaId">
                      <span class="descripcion">
                        <span class="nombre">{{ l.nombre }}</span>
                        <span class="codigo">{{ l.codigo }}</span>
                        @if (precioDeLinea(l); as p) {
                          <span class="precio-unitario" data-precio-linea>{{ p }} c/u</span>
                        }
                        @if (marcaDePrecioDeSucursal(l)) {
                          <span class="origen-precio" data-origen-precio>Precio de sucursal</span>
                        }
                      </span>
                      <span class="importe" data-importe-linea>{{ importeDeLinea(l) }}</span>
                      <div class="controles">
                        <span
                          class="paso-cantidad"
                          role="group"
                          [attr.aria-label]="'Cantidad de ' + l.nombre"
                        >
                          <button
                            type="button"
                            class="paso"
                            data-menos
                            [disabled]="carrito.congelado() || !puedeRestarUno(l)"
                            [attr.aria-label]="'Uno menos de ' + l.nombre"
                            (click)="pasoDeCantidad(l, -1)"
                          >
                            −
                          </button>
                          <ui-campo
                            class="cantidad"
                            [etiqueta]="'Cantidad de ' + l.codigo"
                            [valor]="textoDeCantidad(l)"
                            [error]="cantidadesInvalidas()[l.lineaId] ?? null"
                            [deshabilitado]="carrito.congelado()"
                            (valorChange)="cambiarCantidad(l, $event)"
                            (focusout)="cerrarCaptura(l.lineaId)"
                            (keydown.enter)="alTerminarCantidad(l, $event)"
                          />
                          <button
                            type="button"
                            class="paso"
                            data-mas
                            [disabled]="carrito.congelado()"
                            [attr.aria-label]="'Uno más de ' + l.nombre"
                            (click)="pasoDeCantidad(l, 1)"
                          >
                            +
                          </button>
                        </span>
                        <span class="insignias">
                          @if (etiquetaDeDescuento(l); as d) {
                            <ui-insignia tono="informacion" [texto]="d" />
                          }
                          @if (pideAutorizacion(l)) {
                            <ui-insignia tono="advertencia" texto="Pide autorización" />
                          }
                          @if (faltanteDe(l); as f) {
                            <ui-insignia tono="peligro" [texto]="'Faltan ' + cantidad(f)" />
                          }
                        </span>
                        @if (puedeAjustar() && !l.cotizacionLineaId) {
                          <button
                            uiBoton
                            type="button"
                            tamano="compacto"
                            data-ajuste
                            [disabled]="carrito.congelado()"
                            [attr.aria-label]="'Descuento o precio de ' + l.nombre"
                            (click)="ajustar(l)"
                          >
                            Descuento<span class="solo-lector"> o precio</span>
                          </button>
                        }
                        <button
                          uiBoton
                          type="button"
                          tamano="compacto"
                          variante="fantasma"
                          data-quitar
                          [disabled]="carrito.congelado()"
                          [attr.aria-label]="'Quitar ' + l.nombre"
                          (click)="quitar(l.lineaId)"
                        >
                          Quitar
                        </button>
                      </div>
                    </li>
                  }
                </ul>
                @if (carrito.errorDeCalculo(); as e) {
                  <ui-aviso tono="peligro" data-error-calculo>{{ e.mensaje }}</ui-aviso>
                }
              }
              <div class="fila-acciones" data-quitada>
                <p class="texto" role="status">{{ avisoDeQuitada() }}</p>
                @if (carrito.quitada()) {
                  <button
                    uiBoton
                    type="button"
                    data-deshacer
                    [disabled]="carrito.congelado()"
                    (click)="deshacerQuitar()"
                  >
                    Deshacer
                  </button>
                }
              </div>
              @if (creditoEncendido() && puedeVender()) {
                <section class="credito-venta" aria-label="Crédito del cliente" data-credito-venta>
                  @if (carrito.cliente(); as c) {
                    @if (puedeVerLinea()) {
                      @switch (credito.estado()) {
                        @case ('cargando') {
                          <p class="texto" role="status">
                            Consultando el crédito de {{ c.nombre }}…
                          </p>
                        }
                        @case ('con-linea') {
                          @if (credito.linea(); as l) {
                            <dl class="totales en-linea" data-linea-credito>
                              <dt>Límite</dt>
                              <dd>{{ importe(l.limite) }}</dd>
                              <dt>Saldo</dt>
                              <dd>{{ importe(l.saldo) }}</dd>
                              <dt>Disponible</dt>
                              <dd data-credito-disponible>{{ importe(l.disponible) }}</dd>
                            </dl>
                            @if (l.vencido.bloqueado) {
                              <ui-aviso tono="advertencia" data-credito-vencido>
                                El cliente tiene documentos vencidos: vender a crédito necesita la
                                autorización de otra persona.
                              </ui-aviso>
                            } @else if (excedeElDisponible()) {
                              <ui-aviso tono="advertencia" data-credito-excede>
                                El total pasa del crédito disponible: vender a crédito necesita la
                                autorización de otra persona.
                              </ui-aviso>
                            }
                          }
                        }
                        @case ('sin-linea') {
                          <ui-aviso tono="advertencia" data-credito-sin-linea>
                            {{ c.nombre }} no tiene crédito asignado. Se puede asignar en Crédito.
                          </ui-aviso>
                        }
                        @case ('error') {
                          <ui-aviso tono="advertencia" data-credito-error>
                            No se pudo consultar el crédito del cliente. El servidor decide al
                            vender.
                          </ui-aviso>
                        }
                      }
                    }
                  } @else {
                    <p class="texto" data-credito-publico>
                      Para vender a crédito elige un cliente (<kbd uiTecla>F3</kbd>). Al público en
                      general no se le da crédito.
                    </p>
                  }
                </section>
              }
              @if (puedeElegirUnidad()) {
                @if (carrito.cliente(); as c) {
                  <app-unidad-de-cotizacion
                    etiqueta="Unidad del cliente"
                    [clienteId]="c.id"
                    [valor]="carrito.unidadId()"
                    (valorChange)="carrito.unidadId.set($event)"
                    [errorDeUnidad]="errorDeUnidad()"
                    [deshabilitado]="carrito.congelado()"
                  />
                }
              }
            </div>
            <div class="ticket-pie" data-ticket-pie>
              @if (motivoDicho() !== null && motivoDicho() === motivoSinCobro()) {
                <ui-aviso tono="advertencia" data-motivo-sin-cobro>{{ motivoDicho() }}</ui-aviso>
              }
              @if (creditoDetenido()) {
                <ui-aviso
                  tono="advertencia"
                  titulo="La venta a crédito se detuvo"
                  data-credito-detenido
                >
                  El importe a crédito excede el disponible o el cliente tiene documentos vencidos.
                  No se registró. Pide la autorización o cobra la venta de contado.
                  <span class="fila-acciones">
                    <button
                      uiBoton
                      type="button"
                      data-pedir-autorizacion
                      [disabled]="!puedeVenderACredito() || sinPestana()"
                      (click)="venderACredito()"
                    >
                      Pedir autorización
                    </button>
                    @if (puedeCobrar()) {
                      <button
                        uiBoton
                        type="button"
                        data-pagar-contado
                        [disabled]="!cobrable() || sinPestana() || !conexion.puedeCobrar()"
                        (click)="cobrar()"
                      >
                        Cobrar de contado
                      </button>
                    } @else {
                      <button
                        uiBoton
                        type="button"
                        data-contado-pendiente
                        [disabled]="!cobrable()"
                        (click)="dejarPendiente()"
                      >
                        Dejar de contado, pendiente de cobro
                      </button>
                    }
                  </span>
                </ui-aviso>
              } @else if (errorDeAccion(); as e) {
                <ui-aviso tono="peligro" data-error-accion>{{ e.mensaje }}</ui-aviso>
              }
              @if (carrito.lineas().length > 0) {
                @if (carrito.calculando()) {
                  <p class="texto" data-calculando role="status">Calculando…</p>
                } @else if (totales(); as t) {
                  <dl class="totales" data-totales>
                    <div class="desglose">
                      <dt>Subtotal</dt>
                      <dd>{{ importe(t.subtotal) }}</dd>
                      <dt>Descuento</dt>
                      <dd>{{ importe(t.descuentoTotal) }}</dd>
                      <dt>Impuestos</dt>
                      <dd>{{ importe(t.impuestos) }}</dd>
                    </div>
                    <div class="gran-total">
                      <dt>Total</dt>
                      <dd data-total-venta>{{ importe(t.total) }}</dd>
                    </div>
                  </dl>
                }
              }
              <!-- Las dos regiones están siempre: un lector de pantalla solo anuncia cambios en una región ya presente. -->
              <p class="solo-lector" aria-live="polite" data-total-anunciado>
                {{ totalAnunciado() }}
              </p>
              @if (puedeCobrar()) {
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  tamano="principal"
                  class="boton-cobrar"
                  data-cobrar
                  [disabled]="!cobrable() || sinPestana() || !conexion.puedeCobrar()"
                  (click)="cobrar()"
                >
                  Cobrar <kbd uiTecla>F9</kbd>
                </button>
              }
              <div class="fila-acciones secundarias">
                @if (puedeCobrarConAnticipo()) {
                  <button
                    uiBoton
                    type="button"
                    tamano="compacto"
                    data-con-anticipo
                    [disabled]="!cobrable() || sinPestana() || !conexion.puedeCobrar()"
                    (click)="cobrarConAnticipo()"
                  >
                    <span class="solo-lector">Cobrar </span
                    ><span class="inicial">con anticipo</span>
                  </button>
                }
                @if (creditoEncendido() && puedeVender()) {
                  <button
                    uiBoton
                    type="button"
                    tamano="compacto"
                    data-a-credito
                    [disabled]="!puedeVenderACredito() || sinPestana()"
                    (click)="venderACredito()"
                  >
                    <span class="solo-lector">Vender </span><span class="inicial">a crédito</span>
                    <kbd uiTecla>Alt+C</kbd>
                  </button>
                }
                <button
                  uiBoton
                  type="button"
                  tamano="compacto"
                  data-pendiente
                  [disabled]="!cobrable()"
                  (click)="dejarPendiente()"
                >
                  <span class="solo-lector">Dejar </span><span class="inicial">pendiente</span
                  ><span class="solo-lector"> de cobro</span>
                </button>
                @if (puedeCotizar()) {
                  <button
                    uiBoton
                    type="button"
                    tamano="compacto"
                    data-guardar-cotizacion
                    [disabled]="!puedeGuardarCotizacion"
                    (click)="guardarCotizacion()"
                  >
                    @if (carrito.origen()?.modo === 'edicion') {
                      <span class="inicial">Guardar cambios</span
                      ><span class="solo-lector"> de la cotización</span>
                    } @else {
                      <span class="solo-lector">Guardar como </span
                      ><span class="inicial">cotización</span>
                    }
                    <kbd uiTecla>Alt+G</kbd>
                  </button>
                }
                <button
                  uiBoton
                  type="button"
                  tamano="compacto"
                  data-consultar-precio
                  (click)="consultarPrecio()"
                >
                  <span class="inicial">Consultar precio</span> <kbd uiTecla>F4</kbd>
                </button>
                <button
                  uiBoton
                  type="button"
                  tamano="compacto"
                  variante="destructivo"
                  data-cancelar-venta
                  [disabled]="(!carrito.hayCaptura() && !cola.ocupada()) || carrito.congelado()"
                  (click)="cancelarVenta()"
                >
                  Cancelar<span class="solo-lector"> venta</span>
                </button>
              </div>
              @if (hayCantidadInvalida()) {
                <p class="texto" id="motivo-en-espera" data-motivo-en-espera>
                  En espera: {{ corrigeLasCantidades }}
                </p>
              }
            </div>
          </aside>
        </div>
      }
    </section>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    './estilos.css',
    './venta-mostrador.css',
    './venta-mostrador-diseno.css',
    './venta-mostrador-celular.css',
  ],
  styles: `
    .solo-lector {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip-path: inset(50%);
      white-space: nowrap;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VentaMostrador {
  private readonly sesion = inject(SesionServicio);
  private readonly inyector = inject(Injector);
  protected readonly conexion = inject(ConexionServicio);
  protected readonly avisoSinServidor = AVISO_SIN_SERVIDOR;
  private readonly ventas = inject(VentasServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly cotizaciones = inject(CotizacionesServicio);
  private readonly entrada = inject(EntradaDeTicket);
  private readonly documento = inject(DOCUMENT);
  private readonly pos = inject(PosServicio);
  private readonly atajos = inject(AtajosServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);
  private readonly buscador = inject(BUSCADOR_DE_MOSTRADOR, { optional: true }) ?? crearBuscador();
  private readonly busqueda = viewChild(Busqueda);
  private readonly busquedaEl = viewChild(Busqueda, { read: ElementRef<HTMLElement> });

  protected readonly carrito = new CarritoDeVenta(this.ventas);
  protected readonly cola = new ColaDeLectura(
    this.buscador,
    (r) => this.alAgregar(r),
    () => this.carrito.documentoId(),
  );
  protected readonly controlador = new ControladorDeCobro(this.pos, this.ventas, () =>
    this.sesion.usuario(),
  );

  protected readonly puedeVender = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.vender),
  );
  /** SPEC-CAT-003: solo con el permiso, y nunca con el ticket congelado. */
  protected readonly puedeDarDeAlta = computed(
    () =>
      this.puedeVender() &&
      tienePermiso(this.sesion.permisos(), PERMISO_ALTA_URGENTE) &&
      !this.carrito.congelado(),
  );
  private altaAbierta = false;
  /** El diálogo del alta puede cerrarse porque la pantalla se destruye: lo que sigue ya no le toca a nadie. */
  private destruida = false;
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeVender() && !this.puedeCotizar(),
  );
  /** Sin la bandera `fin` no hay crédito en esta pantalla: ni botón, ni atajo, ni consulta (IT-049). */
  protected readonly creditoEncendido = signal(inject(ENTORNO).banderas?.fin === true);
  protected readonly credito = new CreditoDelCliente(inject(FinanzasServicio));
  protected readonly puedeVerLinea = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.verCredito),
  );
  /** Solo para avisar: el total del servidor contra el disponible del servidor. Quien decide es el servidor (428). */
  protected readonly excedeElDisponible = computed(() => {
    const l = this.credito.linea();
    const total = this.carrito.total();
    return l !== null && total !== null && esMayor(total, l.disponible);
  });
  protected readonly puedeVenderACredito = computed(
    () =>
      this.creditoEncendido() &&
      this.cobrable() &&
      this.carrito.cliente() !== null &&
      this.credito.estado() !== 'sin-linea' &&
      this.credito.estado() !== 'cargando',
  );
  /** El ticket y el cliente de la última venta a crédito enviada: solo a ellos se les ofrece el contado. */
  private readonly enviadaACredito = signal<{ documentoId: string; clienteId?: string } | null>(
    null,
  );
  /**
   * AC-FIN-01: el servidor detuvo la venta a crédito por límite o vencido y nadie la autorizó ahí mismo. El rechazo puede
   * llegar al enviar o al reintentar una respuesta perdida (entonces solo lo tiene el controlador).
   */
  protected readonly creditoDetenido = computed(() => {
    const enviada = this.enviadaACredito();
    const rechazos = [
      this.errorDeAccion(),
      this.controlador.modo() === 'credito' && this.controlador.fase() === 'captura'
        ? this.controlador.error()
        : null,
    ];
    return (
      rechazos.some((e) => e?.cuerpo?.['accion'] === ACCION_EXCEDENTE_DE_CREDITO) &&
      this.carrito.hayCaptura() &&
      enviada?.documentoId === this.carrito.documentoId() &&
      enviada?.clienteId === this.carrito.cliente()?.id
    );
  });
  protected readonly puedeCobrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cobrar),
  );
  /** Sin la bandera `cotizaciones` no hay botón, ni conversión, ni corrección de cotizaciones (IT-049). */
  private readonly cotizacionesEncendidas = inject(ENTORNO).banderas?.cotizaciones === true;
  protected readonly puedeCotizar = computed(
    () => this.cotizacionesEncendidas && tienePermiso(this.sesion.permisos(), PERMISOS_VEN.cotizar),
  );
  /**
   * La unidad viaja con la cotización y con la venta (SPEC-VEN-004); leer las del cliente exige poder consultar terceros.
   * Basta con eso: quien vende sin cotizar también la elige (IT-612).
   */
  protected readonly puedeElegirUnidad = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.consultar),
  );
  private readonly selectorDeUnidad = viewChild(UnidadDeCotizacion);
  /**
   * El rechazo de la unidad vale solo mientras sigan el mismo cliente y la unidad que se rechazó (`id: null`: se rechazó
   * no traer ninguna).
   */
  private readonly unidadRechazada = signal<{
    id: string | null;
    mensaje: string;
    clienteId?: string;
  } | null>(null);
  protected readonly errorDeUnidad = computed(() => {
    const r = this.unidadRechazada();
    return r &&
      r.id === this.carrito.unidadId() &&
      (r.clienteId === undefined || r.clienteId === this.carrito.cliente()?.id)
      ? r.mensaje
      : null;
  });
  private readonly anticiposEncendidos = inject(ENTORNO).banderas?.anticipos === true;
  protected readonly puedeCobrarConAnticipo = computed(
    () =>
      this.anticiposEncendidos &&
      this.puedeCobrar() &&
      this.carrito.cliente() !== null &&
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.anticipo),
  );
  /** IT-515 (cambio 7): el crédito del cliente, resumido junto a su nombre. El detalle sigue en el cuerpo del ticket. */
  protected readonly resumenDeCredito = computed<{
    texto: string;
    tono: 'normal' | 'advertencia';
  } | null>(() => {
    if (!this.creditoEncendido() || !this.puedeVender() || !this.puedeVerLinea()) return null;
    if (!this.carrito.cliente()) return null;
    switch (this.credito.estado()) {
      case 'cargando':
        return { texto: 'Consultando crédito…', tono: 'normal' };
      case 'sin-linea':
        return { texto: 'Sin crédito', tono: 'advertencia' };
      case 'con-linea': {
        const l = this.credito.linea();
        if (!l) return null;
        const aviso = l.vencido.bloqueado
          ? ' · con vencidos'
          : this.excedeElDisponible()
            ? ' · el total lo excede'
            : '';
        return {
          texto: `Crédito disponible ${this.importe(l.disponible)}${aviso}`,
          tono: aviso ? 'advertencia' : 'normal',
        };
      }
      default:
        return null;
    }
  });
  protected readonly puedeAjustar = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.descuentoManual) ||
      tienePermiso(this.sesion.permisos(), PERMISOS_VEN.precioManual),
  );

  protected readonly texto = signal('');
  protected readonly resultados = signal<readonly ResultadoDeMostrador[]>([]);
  /**
   * Diseño 2026-12: con la búsqueda vacía la tabla muestra los más vendidos de la sucursal (reporte de REP), para agregar
   * con flechas y Enter sin escribir. Sin permiso de reportes de ventas o sin la sección encendida, la tabla queda vacía.
   */
  private readonly reportes = inject(ReportesServicio);
  private readonly reportesEncendidos = inject(ENTORNO).banderas?.rep === true;
  protected readonly diasDeMasVendidos = DIAS_DE_MAS_VENDIDOS;
  private readonly masVendidos = signal<readonly ResultadoDeMostrador[]>([]);
  private masVendidosPedidos = false;
  protected readonly enMasVendidos = computed(
    () => this.resultados().length > 0 && this.resultados() === this.masVendidos(),
  );
  /** El texto con el que se buscaron los resultados que se ven: Enter solo usa la fila marcada si el campo dice lo mismo. */
  private textoDeResultados = '';
  /**
   * IT-515 (DEC-262, cambio 3): la fila que se marcó con ↑↓. Sin marcar, Enter manda el código a la cola de lectura como
   * siempre (el lector no pulsa flechas); con una fila marcada, Enter agrega esa fila.
   */
  /** IT-756: guarda el `conceptoId` de la fila marcada, nunca su posición: sobrevive a que lleguen resultados en otro orden. */
  protected readonly marcada = signal<string | null>(null);
  /** La posición de la fila marcada: derivada de `marcada` y de los resultados que se ven. */
  protected readonly indiceMarcado = computed(() => {
    const id = this.marcada();
    if (id === null) return null;
    const i = this.resultados().findIndex((r) => r.conceptoId === id);
    return i < 0 ? null : i;
  });
  protected readonly conExistencia = computed(() =>
    this.resultados().some((r) => r.existencia !== undefined),
  );
  protected readonly conPrecio = computed(() =>
    this.resultados().some((r) => r.precio !== undefined),
  );
  protected readonly marcadaAnunciada = computed(() => {
    const i = this.indiceMarcado();
    const r = i === null ? undefined : this.resultados()[i];
    if (!r) return '';
    const precio = r.precio !== undefined ? `, ${this.importe(r.precio)}` : '';
    return `Marcado ${r.codigo}, ${r.nombre}${precio}. Enter lo agrega.`;
  });
  protected readonly sinResultados = signal<string | null>(null);
  protected readonly errorDeBusqueda = signal<ErrorDeApi | null>(null);
  protected readonly errorDeAccion = signal<ErrorDeApi | null>(null);
  /** Lo escrito en un campo de cantidad que no vale, con la cantidad que conservaba la línea entonces. */
  private readonly erroresDeCantidad = signal<
    Readonly<Record<string, { mensaje: string; cantidad: number; texto: string }>>
  >({});
  /**
   * Lo que se está tecleando en cada campo «Cantidad», hasta Enter o salir de él: `base` es la cantidad que había antes,
   * `escrita` la última que puso el campo y `texto` lo tecleado, que no se reescribe a media captura (el cero inicial de un
   * código se perdería). Un código leído llega tecla a tecla y sus primeros dígitos ya cambiaron la línea.
   */
  private readonly capturasDeCantidad = signal<
    Readonly<Record<string, { base: number; escrita: number; texto: string }>>
  >({});
  protected readonly diferenciaDeTotal = signal<{ antes: number; despues: number } | null>(null);
  protected readonly avisoDeRecuperacion = signal<string | null>(null);
  protected readonly diario = signal(diarioDisponible());
  protected readonly cobroEnOtraPestana = signal(false);
  /** IT-109: sin la marca de la pestaña no sale dinero desde aquí. */
  protected readonly sinPestana = signal(false);
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA;
  protected readonly turno = signal<Turno | null | 'desconocido'>('desconocido');
  protected readonly ultima = signal<{
    folio: string;
    documentoId: string;
    cambio?: number;
    pendiente: boolean;
    credito?: boolean;
    /** El cobro recuperado de un documento (IT-284): tiene comprobante, pero la consulta del pago no trae folio. */
    cobro?: boolean;
  } | null>(null);

  private numeroDeBusqueda = 0;
  private readonly impresos = new Set<string>();
  private esperaId = uuidV7();
  private guardandoEspera = false;
  private readonly intentoDeEspera = new IntentoLogico();
  private readonly intentoDeCotizacion = new IntentoLogico();
  /** Con la cotización en camino el ticket no cambia: la respuesta habla de lo que se envió (IT-313, A2). */
  protected readonly guardandoCotizacion = signal(false);
  /** Lo que se leyó mientras tanto y no entró: se dice, no se pierde en silencio. */
  protected readonly noAgregados = signal<readonly string[]>([]);
  protected readonly cotizacionGuardada = signal<{ id: string; folio: string } | null>(null);

  protected readonly cantidad = formatearCantidad;
  protected readonly esMayor = esMayor;
  protected readonly moneda = computed(() => this.carrito.calculo()?.moneda ?? 'MXN');
  protected readonly importe = (n: number) => formatearImporte(n, this.moneda());
  protected readonly totales = computed(() =>
    this.carrito.listoParaCobrar() ? (this.carrito.calculo()?.totales ?? null) : null,
  );

  /** La frase que oye un lector de pantalla; vacía mientras no hay total del servidor. */
  protected readonly totalAnunciado = computed(() => {
    const t = this.totales();
    return t ? `Total ${this.importe(t.total)}` : '';
  });
  protected readonly avisoDeQuitada = computed(() => {
    const q = this.carrito.quitada();
    return q ? `Se quitó ${q.linea.nombre || q.linea.codigo}.` : '';
  });

  protected readonly errorDeTurno = signal<ErrorDeApi | null>(null);
  /** Por qué no se puede cobrar ahora mismo; `null` si se puede. */
  protected readonly motivoSinCobro = computed(() => {
    if (!this.puedeCobrar()) return 'No tienes permiso para cobrar.';
    if (this.guardandoCotizacion())
      return 'Se está guardando la cotización: espera la respuesta antes de cobrar.';
    if (!this.conexion.puedeCobrar()) return AVISO_SIN_SERVIDOR;
    if (this.controlador.fase() !== 'captura')
      return 'Hay un cobro sin resolver: resuélvelo antes de cobrar otra vez.';
    if (!this.puedeVender()) return 'No tienes permiso para vender.';
    if (this.carrito.lineas().length === 0)
      return 'El ticket está vacío: agrega un producto antes de cobrar.';
    if (this.hayCantidadInvalida()) return CORRIGE_LAS_CANTIDADES;
    if (this.carrito.calculando())
      return 'El total todavía se está calculando. Vuelve a cobrar en un momento.';
    if (!this.carrito.listoParaCobrar())
      return 'Todavía no hay un total del servidor para este ticket: no se puede cobrar.';
    if (this.carrito.origen()?.modo === 'edicion')
      return 'Estás corrigiendo una cotización: guárdala o cancélala antes de cobrar.';
    return this.avisoDeTurno();
  });
  /** Lo que se contestó al último intento de cobrar; deja de verse en cuanto ya no es cierto. */
  protected readonly motivoDicho = signal<string | null>(null);

  protected readonly avisoDeTurno = computed(() => {
    const t = this.turno();
    if (!this.puedeCobrar() || t === 'desconocido') return null;
    if (t === null) return 'No tienes un turno abierto. Ábrelo en Caja para poder cobrar.';
    if (t.deDiaAnterior)
      return 'Tu turno es de un día anterior. Haz el corte en Caja y abre uno nuevo antes de cobrar.';
    return null;
  });
  /**
   * Los campos que hoy muestran una cantidad inválida: mientras haya uno, nada sale del ticket, porque la línea conserva la
   * última válida y no la que se ve (IT-243, A1). Si la línea cambió de cantidad, el campo ya muestra la nueva.
   */
  protected readonly cantidadesInvalidas = computed(() => {
    const errores = this.erroresDeCantidad();
    const vigentes: Record<string, string> = {};
    for (const l of this.carrito.lineas()) {
      const e = errores[l.lineaId];
      if (e && e.cantidad === l.cantidad) vigentes[l.lineaId] = e.mensaje;
    }
    return vigentes;
  });
  protected readonly hayCantidadInvalida = computed(
    () => Object.keys(this.cantidadesInvalidas()).length > 0,
  );
  protected readonly corrigeLasCantidades = CORRIGE_LAS_CANTIDADES;
  protected readonly cobrable = computed(
    () =>
      this.puedeVender() &&
      this.carrito.listoParaCobrar() &&
      !this.hayCantidadInvalida() &&
      this.carrito.origen()?.modo !== 'edicion' &&
      !this.cola.ocupada() &&
      !this.guardandoCotizacion() &&
      this.controlador.fase() === 'captura' &&
      this.avisoDeTurno() === null,
  );

  constructor() {
    // La línea del cliente del ticket, solo si la bandera está encendida y la persona puede verla.
    effect(() => {
      const c = this.carrito.cliente();
      const ver = this.creditoEncendido() && this.puedeVerLinea();
      untracked(() => void this.credito.cargar(ver && c ? c.id : null));
    });
    capturaDeLaSesion(
      () => this.carrito.hayCaptura() || this.controlador.sinRespuesta || this.cola.ocupada(),
      () => {
        this.empezarTicketNuevo();
        this.controlador.descartar();
        this.fijarResultados([]);
        this.texto.set('');
        this.ultima.set(null);
        this.diferenciaDeTotal.set(null);
        this.errorDeAccion.set(null);
        this.noAgregados.set([]);
      },
    );
    // Otro ticket (otro `documentoId`) no hereda el rechazo de la unidad del anterior (IT-612).
    effect(() => {
      this.carrito.documentoId();
      untracked(() => this.unidadRechazada.set(null));
    });
    // Con un envío en curso o sin respuesta, nada del ticket se edita ni se recalcula (L27).
    effect(() => {
      const f = this.controlador.fase();
      this.carrito.congelado.set(
        this.guardandoCotizacion() ||
          f === 'enviando' ||
          f === 'por-confirmar' ||
          f === 'consultando' ||
          f === 'no-registrado',
      );
    });
    // La venta (o el documento pendiente) quedó registrada: el ticket se vacía y queda a la vista su folio.
    effect(() => {
      if (this.controlador.fase() !== 'registrado') return;
      const r = this.controlador.resuelto();
      const modo = this.controlador.modo();
      untracked(() => {
        if (r && modo !== 'documento') {
          this.ultima.set({
            folio: r.folio,
            documentoId: r.documentoId,
            ...(r.cambio !== undefined ? { cambio: r.cambio } : {}),
            pendiente: modo === 'pendiente',
            ...(modo === 'credito' ? { credito: true } : {}),
          });
        }
        if (modo !== 'documento') {
          this.empezarTicketNuevo();
          this.texto.set('');
          this.fijarResultados([]);
          this.diferenciaDeTotal.set(null);
        }
        // Un documento pendiente no abre diálogo: queda a la vista y la pantalla sigue con otra venta.
        if (modo === 'pendiente' || modo === 'credito') this.controlador.nuevaVenta();
      });
    });

    const baja = [
      this.atajos.registrar({
        tecla: 'F2',
        alcance: 'pantalla',
        descripcion: 'Buscar',
        accion: () => this.busqueda()?.enfocar(),
      }),
      this.atajos.registrar({
        tecla: 'F3',
        alcance: 'pantalla',
        descripcion: 'Cliente',
        accion: () => void this.elegirCliente(),
      }),
      this.atajos.registrar({
        tecla: 'F4',
        alcance: 'pantalla',
        descripcion: 'Consultar precio',
        accion: () => void this.consultarPrecio(),
      }),
      this.atajos.registrar({
        tecla: 'F8',
        alcance: 'pantalla',
        descripcion: 'En espera',
        accion: () => void this.guardarEnEspera(),
      }),
      this.atajos.registrar({
        tecla: 'F9',
        alcance: 'pantalla',
        descripcion: 'Cobrar',
        accion: () => void this.cobrar(),
      }),
    ];
    baja.push(
      this.atajos.registrar({
        tecla: 'Alt+E',
        alcance: 'pantalla',
        descripcion: 'Ventas en espera',
        accion: () => void this.verEnEspera(),
      }),
      this.atajos.registrar({
        tecla: 'Alt+D',
        alcance: 'pantalla',
        descripcion: 'Descuento',
        accion: () => void this.ajustarUltima(),
      }),
    );
    if (this.creditoEncendido())
      baja.push(
        this.atajos.registrar({
          tecla: 'Alt+C',
          alcance: 'pantalla',
          descripcion: 'Vender a crédito',
          accion: () => void this.venderACredito(),
        }),
      );
    // Los permisos llegan o cambian con la pantalla abierta (al volver a autenticarse se piden otra vez).
    effect((alLimpiar) => {
      if (!this.puedeCotizar()) return;
      alLimpiar(
        untracked(() =>
          this.atajos.registrar({
            tecla: 'Alt+G',
            alcance: 'pantalla',
            descripcion: 'Guardar cotización',
            accion: () => void this.guardarCotizacion(),
          }),
        ),
      );
    });
    effect((alLimpiar) => {
      if (!this.puedeDarDeAlta()) return;
      alLimpiar(
        untracked(() =>
          this.atajos.registrar({
            tecla: 'Alt+A',
            alcance: 'pantalla',
            descripcion: 'Dar de alta lo que no se encontró',
            accion: () => this.darDeAltaLoNoEncontrado(),
          }),
        ),
      );
    });
    inject(DestroyRef).onDestroy(() => {
      this.destruida = true;
      baja.forEach((b) => b());
    });

    // Los más vendidos se piden una vez, cuando ya se saben los permisos.
    effect(() => {
      if (this.sesion.permisosListos()) untracked(() => void this.cargarMasVendidos());
    });

    // Al entrar, lo que lea el escáner ya tiene a dónde llegar.
    this.volverABusqueda();
    void this.iniciar();
  }

  /**
   * Diseño §7: tras cada acción el foco vuelve a la búsqueda, o el Enter del lector volvería a pulsar el botón (IT-243, A2).
   * Se espera a que la pantalla se pinte: hasta entonces el campo puede seguir deshabilitado.
   */
  protected volverABusqueda(): void {
    afterNextRender(() => this.busqueda()?.enfocar(), { injector: this.inyector });
  }

  protected quitar(lineaId: string): void {
    this.carrito.quitar(lineaId);
    this.volverABusqueda();
  }

  protected deshacerQuitar(): void {
    this.carrito.reponer();
    this.volverABusqueda();
  }

  private async iniciar(): Promise<void> {
    const pestana = pestanaDisponible().then((hay) => {
      this.sinPestana.set(!hay);
      return hay;
    });
    if (this.puedeCobrar()) await this.revisarTurno();
    // Ya se sabe si esta pestaña es una recarga (conserva su dueño) o un duplicado (tiene el suyo).
    const hayPestana = await pestana;
    const usuario = hayPestana ? this.sesion.usuario() : null;
    let otraViva = usuario !== null && cobrosDeOtraPestana(usuario).length > 0;
    let pendiente: EntradaDeDiario | undefined;
    for (const e of usuario ? cobrosSinResolver(usuario) : []) {
      // El abono lo recupera su propia pantalla (Crédito): aquí no se toca.
      if (e.tipo === 'abono') continue;
      // Con Web Locks, la vida la dice el candado: una pestaña en segundo plano con el reloj limitado no está muerta.
      if (e.dueno !== duenoDeEstaPestana() && (await pestanaViva(e.dueno)) === true)
        otraViva = true;
      else pendiente ??= e;
    }
    this.cobroEnOtraPestana.set(otraViva);
    if (pendiente) {
      const clase = claseDeEntrada(pendiente);
      const textos = TEXTOS_DE_RECUPERACION[clase];
      this.avisoDeRecuperacion.set(textos.consultando);
      await this.controlador.recuperar(pendiente);
      const f = this.controlador.fase();
      if (f === 'registrado') {
        const r = this.controlador.resuelto();
        this.avisoDeRecuperacion.set(textos.si(r?.folio));
        // Solo lo que tiene un documento de venta detrás ofrece su comprobante: una reversa o un abono, no (IT-284).
        if (r && (clase === 'venta' || clase === 'cobro')) {
          this.ultima.set({
            folio: r.folio,
            documentoId: r.documentoId,
            pendiente: false,
            ...(clase === 'cobro' ? { cobro: true } : {}),
          });
        }
        // Lo que no es una venta no pasa por el cierre del ticket: se suelta aquí.
        if (this.controlador.modo() === 'documento') this.controlador.nuevaVenta();
      } else if (f === 'no-registrado') {
        this.avisoDeRecuperacion.set(textos.no);
        this.controlador.cancelarEnvio();
      } else {
        this.avisoDeRecuperacion.set(null);
      }
    }
    const recuperar = this.ruta.snapshot.queryParamMap.get('recuperar');
    if (recuperar) await this.recuperarDeEspera(recuperar);
    const convertir = this.ruta.snapshot.queryParamMap.get('cotizacion');
    const corregir = this.ruta.snapshot.queryParamMap.get('editarCotizacion');
    if ((convertir || corregir) && this.cotizacionesEncendidas) {
      // Se quita de la dirección: recargar no debe convertir otra vez.
      void this.router.navigate([], {
        queryParams: { cotizacion: null, editarCotizacion: null },
        queryParamsHandling: 'merge',
        replaceUrl: true,
      });
      if (this.carrito.hayCaptura())
        this.errorDeAccion.set({
          clase: 'regla',
          mensaje: 'Hay una venta en captura. Termínala o cancélala antes de traer una cotización.',
          recargar: false,
        });
      else if (convertir) await this.convertirCotizacion(convertir);
      else if (corregir) await this.corregirCotizacion(corregir);
    }
    if (!recuperar && !convertir && !corregir) this.tomarEntrada();
  }

  /**
   * Lo que reunió otra pantalla entra como ticket nuevo (SPEC-VEN-002 §14.5). Si ahora no se puede cargar, la entrada se
   * conserva para la siguiente vez que se abra la venta.
   */
  private tomarEntrada(): void {
    if (!this.cotizacionesEncendidas || !this.puedeCotizar() || !this.entrada.hay()) return;
    if (this.carrito.hayCaptura() || this.cola.ocupada() || this.controlador.fase() !== 'captura') {
      this.errorDeAccion.set({
        clase: 'regla',
        mensaje:
          'Hay una venta en curso: lo que juntaste para cotizar sigue guardado. Termina o cancela esta venta y vuelve a abrir Venta.',
        recargar: false,
      });
      return;
    }
    this.carrito.cargarDeEntrada(this.entrada.lineas(), this.entrada.contexto());
    this.entrada.vaciar();
  }

  /** Una operación anterior que había quedado sin confirmar ya se supo: si quedó hecha, su folio queda a la vista. */
  protected alResolverAnterior(x: { documentoId: string; existe: 'si' | 'no' }): void {
    const textos = TEXTOS_DE_RECUPERACION[this.controlador.claseRecuperada(x.documentoId)];
    this.avisoDeRecuperacion.set(x.existe === 'si' ? textos.si() : textos.no);
  }

  protected async revisarTurno(): Promise<void> {
    const r = await this.pos.turnoActual();
    this.turno.set(r.ok ? r.valor : 'desconocido');
    this.errorDeTurno.set(r.ok ? null : r.error);
  }

  protected revisarDiario(): void {
    this.diario.set(diarioDisponible());
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }

  /** `F4`: solo consulta; el ticket no cambia y al cerrar el foco vuelve a la búsqueda. */
  protected async consultarPrecio(): Promise<void> {
    if (this.sinPermiso()) return;
    const clienteId = this.carrito.cliente()?.id;
    const ref = this.superposicion.abrirDialogo<void, DatosDeConsultaDePrecio>(DialogoDePrecio, {
      titulo: 'Consultar precio',
      datos: { buscador: this.buscador, ...(clienteId ? { clienteId } : {}) },
    });
    await firstValueFrom(ref.cerrado);
    this.busqueda()?.enfocar();
  }

  // ---- alta urgente (SPEC-CAT-003) ----

  protected darDeAltaLoNoEncontrado(): void {
    const sinNada = this.sinResultados();
    if (sinNada) {
      void this.darDeAlta(sinNada);
      return;
    }
    const lectura = this.cola.lecturas().find((l) => l.estado === 'sin-resultados');
    if (lectura) void this.darDeAlta(lectura.codigo, lectura.id);
  }

  /**
   * La lista es la de la venta, sin selector (DEC-264): la que el servidor ya usó al calcular el ticket. Con el cálculo en
   * camino o sin líneas no se sabe aquí, y el diálogo decide qué puede hacer.
   */
  private listaDeLaVenta(): DatosDeAltaUrgenteEnDialogo['lista'] {
    const calculo = this.carrito.calculo();
    if (!calculo || this.carrito.calculando()) return null;
    // Una línea de precio convenido no sale de ninguna lista: su identificador viene en ceros.
    const id = calculo.lineas.find((l) => /[1-9a-z]/i.test(l.listaPrecioId ?? ''))?.listaPrecioId;
    return id ? { id, conImpuesto: calculo.preciosConImpuesto } : null;
  }

  protected async darDeAlta(texto: string, lecturaId?: number): Promise<void> {
    if (!this.puedeDarDeAlta() || this.altaAbierta) return;
    this.altaAbierta = true;
    const ref = this.superposicion.abrirDialogo<
      ResultadoDeAltaUrgente,
      DatosDeAltaUrgenteEnDialogo
    >(AltaUrgente, {
      titulo: 'Dar de alta la pieza',
      ancho: 'amplio',
      datos: { texto: texto.trim(), lista: this.listaDeLaVenta() },
    });
    const r = await firstValueFrom(ref.cerrado);
    this.altaAbierta = false;
    if (this.destruida) return;
    if (r?.tipo === 'usar') {
      if (this.carrito.congelado()) {
        // La lectura se queda a la vista: la pieza no está en el ticket.
        this.notificaciones.mostrar(
          `La pieza ${r.concepto.codigo} está en el catálogo, pero no entró al ticket porque quedó congelado: agrégala en el siguiente.`,
        );
        return;
      }
      if (lecturaId !== undefined) this.cola.descartar(lecturaId);
      this.agregar(r.concepto);
    } else if (r?.tipo === 'alta-normal') {
      await this.altaNormal(r.inicial);
    } else {
      this.volverABusqueda();
    }
  }

  /** Sin enlace con la central el alta es la del catálogo, con su propio permiso; aquí no se pierde el ticket. */
  private async altaNormal(inicial: DatosDeAltaNormal): Promise<void> {
    if (!tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarConceptos)) return;
    const p = { pagina: 1, tamano: 200 };
    const [c, m, u, i] = await Promise.all([
      this.catalogo.listarClasificacion('categorias', p),
      this.catalogo.listarClasificacion('marcas', p),
      this.catalogo.listarClasificacion('unidades', p),
      this.catalogo.listarImpuestos(p),
    ]);
    if (this.destruida) return;
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeConcepto>(
      ConceptoFormulario,
      {
        titulo: 'Nuevo concepto',
        ancho: 'amplio',
        datos: {
          concepto: null,
          inicial,
          categorias: c.ok ? c.valor.datos : [],
          marcas: m.ok ? m.valor.datos : [],
          unidades: u.ok ? u.valor.datos : [],
          impuestos: i.ok ? i.valor.datos : [],
        },
      },
    );
    const creado = await firstValueFrom(ref.cerrado);
    if (this.destruida) return;
    if (creado === true)
      this.notificaciones.mostrar('Falta ponerle precio en el catálogo para poder venderlo.');
    this.volverABusqueda();
  }

  // ---- búsqueda ----

  protected async alEscribir(q: string): Promise<void> {
    const mio = ++this.numeroDeBusqueda;
    if (!q.trim()) {
      this.mostrarMasVendidos();
      this.sinResultados.set(null);
      return;
    }
    const r = await this.buscador.buscar(q);
    if (mio !== this.numeroDeBusqueda) return;
    this.mostrarResultados(r, q);
  }

  /**
   * Enter (o el fin de lectura del lector): el código entra a la cola de lectura y el campo queda libre para el siguiente al
   * instante. Cada código agrega su propio resultado, en orden (ver `ColaDeLectura`).
   */
  protected alPulsarEnter(q: string): void {
    this.conElDedo = false;
    if (!q.trim()) {
      this.agregarMasVendidoMarcado();
      return;
    }
    if (this.guardandoCotizacion()) {
      this.numeroDeBusqueda++;
      this.noAgregados.update((n) => [...n, q.trim()]);
      this.texto.set('');
      this.vaciarCampo();
      return;
    }
    if (this.carrito.congelado()) {
      this.errorDeAccion.set({
        clase: 'regla',
        mensaje: 'Hay un cobro sin confirmar: no se puede agregar nada hasta resolverlo.',
        recargar: false,
      });
      return;
    }
    const i = this.indiceMarcado();
    const fila = i === null ? undefined : this.resultados()[i];
    if (fila && q.trim() === this.textoDeResultados.trim()) {
      this.numeroDeBusqueda++;
      this.agregar(fila);
      return;
    }
    // Las sugerencias que venían en camino ya no corresponden a lo que hay en el campo.
    this.numeroDeBusqueda++;
    this.mostrarMasVendidos();
    this.sinResultados.set(null);
    this.errorDeBusqueda.set(null);
    this.texto.set('');
    this.vaciarCampo();
    this.cola.encolar(q);
  }

  /** Un producto de la cola entra al ticket. No toca el campo: puede estar escribiéndose el código siguiente. */
  private alAgregar(r: ResultadoDeMostrador): void {
    this.noAgregados.set([]);
    this.carrito.agregar({ conceptoId: r.conceptoId, codigo: r.codigo, nombre: r.nombre });
    this.errorDeAccion.set(null);
    this.motivoDicho.set(null);
    this.diferenciaDeTotal.set(null);
    this.ultima.set(null);
  }

  private fijarResultados(r: readonly ResultadoDeMostrador[], q = ''): void {
    this.resultados.set(r);
    this.textoDeResultados = q;
    // IT-756: la marca sigue al concepto; si la búsqueda nueva ya no lo trae, se limpia.
    const id = this.marcada();
    if (id !== null && !r.some((x) => x.conceptoId === id)) this.marcada.set(null);
  }

  /** ↑↓ en la búsqueda marcan una fila de los resultados; el texto del campo no cambia. */
  protected alMoverMarca(evento: KeyboardEvent): void {
    this.conElDedo = false;
    if (evento.key !== 'ArrowDown' && evento.key !== 'ArrowUp') return;
    if (evento.altKey || evento.ctrlKey || evento.metaKey || evento.shiftKey) return;
    const n = this.resultados().length;
    if (n === 0) return;
    evento.preventDefault();
    const i = this.indiceMarcado();
    const abajo = evento.key === 'ArrowDown';
    const destino =
      i === null ? (abajo ? 0 : n - 1) : abajo ? Math.min(i + 1, n - 1) : Math.max(i - 1, 0);
    this.marcada.set(this.resultados()[destino].conceptoId);
    // La tabla tiene su propio desplazamiento: la fila marcada se mantiene a la vista.
    this.verFilaMarcada();
  }

  private verFilaMarcada(): void {
    const id = this.marcada();
    if (id === null) return;
    afterNextRender(
      () => {
        const fila = this.documento.querySelector(`[data-resultado="${CSS.escape(id)}"]`);
        fila?.scrollIntoView?.({ block: 'nearest' });
      },
      { injector: this.inyector },
    );
  }

  private mostrarResultados(r: Awaited<ReturnType<typeof this.buscador.buscar>>, q: string): void {
    if (r.ok) {
      this.errorDeBusqueda.set(null);
      this.fijarResultados(r.valor.datos, q);
      this.sinResultados.set(r.valor.datos.length === 0 ? q : null);
    } else {
      this.fijarResultados([]);
      this.sinResultados.set(null);
      this.errorDeBusqueda.set(r.error);
    }
  }

  /** IT-748: doble clic en la fila = el botón «Agregar» (mismo método; la fila desaparece al agregar, no hay segundo disparo). */
  protected alDobleClicResultado(evento: Event, r: ResultadoDeMostrador): void {
    const el = evento.target as HTMLElement | null;
    if (el?.closest('button, a, input, select, textarea')) return;
    // Varios doble clic seguidos agregan una sola vez: el tercer y cuarto clic llegan como otro `dblclick` (detail 4), y
    // la fila sigue en pantalla hasta el siguiente pintado. Se ignora lo que llega antes de que la fila desaparezca.
    if (evento instanceof MouseEvent && evento.detail > 2) return;
    const ahora = Date.now();
    const previo = this.ultimoDobleClic;
    if (
      previo &&
      previo.conceptoId === r.conceptoId &&
      ahora - previo.en < ESPERA_ENTRE_DOBLE_CLIC_MS
    )
      return;
    this.ultimoDobleClic = { conceptoId: r.conceptoId, en: ahora };
    this.agregar(r);
  }

  /**
   * Un clic en la fila la marca (como las flechas) y devuelve el foco a la búsqueda, para seguir con ↑↓ y Enter. Con el
   * dedo no: el foco abriría el teclado del celular encima de la lista.
   */
  protected alTocarResultado(evento: Event, r: ResultadoDeMostrador): void {
    const el = evento.target as HTMLElement | null;
    if (el?.closest('button, a, input, select, textarea')) return;
    this.marcada.set(r.conceptoId);
    if (!this.conElDedo) this.busqueda()?.enfocar();
  }

  /** Si lo último en la lista de resultados se tocó con el dedo: entonces no se manda el foco a la búsqueda. */
  private conElDedo = false;

  protected alApuntar(evento: PointerEvent): void {
    this.conElDedo = evento.pointerType === 'touch' || evento.pointerType === 'pen';
  }

  /**
   * Enter con la búsqueda vacía agrega la fila marcada de los más vendidos, con las mismas reglas que Enter con texto:
   * nada mientras se guarda una cotización ni con un cobro sin confirmar.
   */
  private agregarMasVendidoMarcado(): void {
    if (!this.enMasVendidos()) return;
    const i = this.indiceMarcado();
    const fila = i === null ? undefined : this.resultados()[i];
    if (!fila) return;
    if (this.guardandoCotizacion()) return;
    if (this.carrito.congelado()) {
      this.errorDeAccion.set({
        clase: 'regla',
        mensaje: 'Hay un cobro sin confirmar: no se puede agregar nada hasta resolverlo.',
        recargar: false,
      });
      return;
    }
    this.numeroDeBusqueda++;
    this.agregar(fila);
  }

  /** Con la búsqueda vacía, la tabla vuelve a los más vendidos; la marca queda en la primera fila. */
  private mostrarMasVendidos(): void {
    const m = this.masVendidos();
    this.fijarResultados(m);
    if (m.length > 0 && this.marcada() === null) this.marcada.set(m[0].conceptoId);
  }

  private puedeVerMasVendidos(): boolean {
    const p = this.sesion.permisos();
    return (
      this.reportesEncendidos &&
      (tienePermiso(p, PERMISOS_REP.ventas) || tienePermiso(p, PERMISOS_REP.ventasPropias))
    );
  }

  /**
   * Los más vendidos por cantidad de los últimos días de la sucursal. El reporte no trae precio ni existencia: se completan
   * con la búsqueda de mostrador por código, que es la misma que usa la pantalla. Un fallo deja la tabla vacía, sin aviso.
   */
  private async cargarMasVendidos(): Promise<void> {
    if (this.masVendidosPedidos || !this.puedeVerMasVendidos()) return;
    this.masVendidosPedidos = true;
    const c = await this.sesion.contextoDeSesion();
    const hoy = hoyEnZona(c?.sucursal.zonaHoraria);
    if (hoy === null || this.destruida) return;
    const [a, m, d] = hoy.split('-').map(Number);
    const inicio = new Date(Date.UTC(a, m - 1, d - (DIAS_DE_MAS_VENDIDOS - 1)));
    const desde = inicio.toISOString().slice(0, 10);
    const r = await this.reportes.consultar({
      reporte: 'mas-vendidos',
      filtros: { desde, hasta: hoy, por: 'cantidad' },
      pagina: 1,
      tamano: CUANTOS_MAS_VENDIDOS,
    });
    if (!r.ok || this.destruida) return;
    const filas = r.valor.datos
      .filter((f) => typeof f.conceptoId === 'string' && typeof f['codigo'] === 'string')
      .slice(0, CUANTOS_MAS_VENDIDOS)
      .map((f): ResultadoDeMostrador => ({
        conceptoId: f.conceptoId as string,
        codigo: f['codigo'] as string,
        nombre: typeof f['descripcion'] === 'string' ? f['descripcion'] : (f['codigo'] as string),
      }));
    const completas = await Promise.all(
      filas.map(async (f) => {
        const b = await this.buscador.buscar(f.codigo);
        const igual = b.ok ? b.valor.datos.find((x) => x.conceptoId === f.conceptoId) : undefined;
        return igual ?? f;
      }),
    );
    if (this.destruida) return;
    this.masVendidos.set(completas);
    // Solo si la persona no escribió ni tiene otra cosa en la tabla mientras llegaban.
    if (!this.texto().trim() && this.resultados().length === 0) this.mostrarMasVendidos();
  }

  /** El último producto agregado con doble clic y cuándo, para no agregarlo dos veces por clics repetidos. */
  private ultimoDobleClic: { readonly conceptoId: string; readonly en: number } | null = null;

  protected agregar(r: ResultadoDeMostrador): void {
    if (this.carrito.congelado()) return;
    this.carrito.agregar({ conceptoId: r.conceptoId, codigo: r.codigo, nombre: r.nombre });
    this.fijarResultados([]);
    this.mostrarMasVendidos();
    // La marca se queda en lo que se acaba de agregar si está en los más vendidos, para seguir desde ahí.
    if (this.resultados().some((x) => x.conceptoId === r.conceptoId)) {
      this.marcada.set(r.conceptoId);
      this.verFilaMarcada();
    }
    this.sinResultados.set(null);
    this.texto.set('');
    this.errorDeAccion.set(null);
    this.diferenciaDeTotal.set(null);
    this.ultima.set(null);
    // Agregado con el dedo desde la lista: se vacía el campo sin abrir el teclado del celular.
    if (this.conElDedo) {
      this.conElDedo = false;
      this.vaciarCampo();
    } else this.limpiarYEnfocar();
  }

  protected buscarOtro(): void {
    this.sinResultados.set(null);
    this.texto.set('');
    this.limpiarYEnfocar();
  }

  /** Deja libre el campo de búsqueda al instante: el lector ya está escribiendo el código siguiente. */
  private vaciarCampo(): void {
    const entrada = this.busquedaEl()?.nativeElement.querySelector('input');
    if (entrada) entrada.value = '';
    // También el modelo del campo: un lector puede escribir y pulsar Enter dos veces antes de que la pantalla se actualice.
    this.busqueda()?.valor.set('');
  }

  private limpiarYEnfocar(): void {
    this.vaciarCampo();
    this.busqueda()?.enfocar();
  }

  // ---- ticket ----

  /** Celular (diseño 2026-12): el ticket es una hoja que se abre desde la barra inferior. En escritorio no cambia nada. */
  protected readonly ticketAbierto = signal(false);

  /** Lo que dice la barra del ticket en el celular. */
  protected readonly resumenDelTicket = computed(() => {
    const n = this.carrito.lineas().length;
    return n === 0 ? 'Ticket vacío' : n === 1 ? '1 producto' : `${n} productos`;
  });

  /** «−» solo si queda más de una unidad: para quitar el renglón está «Quitar». */
  protected puedeRestarUno(l: LineaCapturada): boolean {
    return esMayor(l.cantidad, 1);
  }

  /**
   * Botones «−» y «+» del prototipo: pasan por la misma captura que escribir la cantidad, así que valen las mismas reglas
   * (decimales con punto, mayor que cero) y la misma cola de cálculo. Se suma con la utilidad decimal, nunca con `+`.
   */
  protected pasoDeCantidad(l: LineaCapturada, paso: 1 | -1): void {
    const actual = this.carrito.lineas().find((x) => x.lineaId === l.lineaId)?.cantidad;
    if (actual === undefined) return;
    const nueva = paso === 1 ? sumar(actual, 1) : restar(actual, 1);
    if (!esMayor(nueva, 0)) return;
    this.cambiarCantidad(l, String(nueva));
    this.cerrarCaptura(l.lineaId);
  }

  /** Mientras se teclea o hay un error vigente, el campo conserva lo escrito. */
  protected textoDeCantidad(l: LineaCapturada): string {
    const e = this.erroresDeCantidad()[l.lineaId];
    if (e && e.cantidad === l.cantidad) return e.texto;
    const c = this.capturasDeCantidad()[l.lineaId];
    return c && c.escrita === l.cantidad ? c.texto : String(l.cantidad);
  }

  protected cambiarCantidad(l: LineaCapturada, texto: string): void {
    const actual = this.carrito.lineas().find((x) => x.lineaId === l.lineaId)?.cantidad;
    if (actual === undefined) return;
    const previa = this.capturasDeCantidad()[l.lineaId];
    // Lo que otra lectura sumó mientras se tecleaba se conserva sobre la cantidad de antes.
    const base = previa ? sumar(previa.base, restar(actual, previa.escrita)) : actual;
    const esCodigo = ENTERO_QUE_PARECE_CODIGO.test(texto.trim());
    const n = esCodigo ? null : leerDecimal(texto);
    const error = esCodigo
      ? MENSAJE_CANTIDAD_QUE_PARECE_CODIGO
      : n === null
        ? texto.includes(',')
          ? MENSAJE_COMA
          : 'Escribe la cantidad con punto decimal (hasta cuatro decimales).'
        : n === 0
          ? 'La cantidad debe ser mayor que cero.'
          : null;
    // Un código no es una cantidad: ni sus primeros dígitos se quedan en la línea (H-31 B).
    const nueva = esCodigo ? base : error || n === null ? actual : n;
    this.capturasDeCantidad.update((m) => ({ ...m, [l.lineaId]: { base, escrita: nueva, texto } }));
    this.erroresDeCantidad.update((m) => {
      const { [l.lineaId]: _, ...resto } = m;
      void _;
      return error ? { ...resto, [l.lineaId]: { mensaje: error, cantidad: nueva, texto } } : resto;
    });
    if (nueva !== actual) this.carrito.cambiarCantidad(l.lineaId, nueva);
  }

  private olvidarCantidades(): void {
    this.erroresDeCantidad.set({});
    this.capturasDeCantidad.set({});
  }

  protected cerrarCaptura(lineaId: string): void {
    this.capturasDeCantidad.update((m) => {
      const { [lineaId]: _, ...resto } = m;
      void _;
      return resto;
    });
  }

  /**
   * Diseño §7, escáner: el Enter de «Cantidad» devuelve el foco a la búsqueda, o la lectura siguiente se volvería cantidad.
   * Con error se queda y selecciona el texto, para sobrescribirlo.
   */
  protected alTerminarCantidad(l: LineaCapturada, evento: Event): void {
    evento.preventDefault();
    this.cerrarCaptura(l.lineaId);
    if (this.cantidadesInvalidas()[l.lineaId]) (evento.target as HTMLInputElement).select();
    else this.busqueda()?.enfocar();
  }

  protected importeDeLinea(l: LineaCapturada): string {
    const c = this.carrito.calculada(l.lineaId);
    return c && !this.carrito.calculando() ? this.importe(c.importe) : '';
  }

  /** «Precio de sucursal» solo cuando el servidor lo dice en el cálculo vigente; nunca mientras recalcula. */
  protected marcaDePrecioDeSucursal(l: LineaCapturada): boolean {
    const c = this.carrito.calculada(l.lineaId);
    return !!c && !this.carrito.calculando() && c.origenPrecio === 'sucursal';
  }

  /** El precio unitario que aplicó el servidor; vacío mientras calcula. */
  protected precioDeLinea(l: LineaCapturada): string {
    const c = this.carrito.calculada(l.lineaId);
    return c && !this.carrito.calculando() ? this.importe(c.precioAplicado) : '';
  }

  protected etiquetaDeDescuento(l: LineaCapturada): string | null {
    const d = this.carrito.calculada(l.lineaId)?.descuento;
    if (!d || d.tipo === 'ninguno') return l.precioManual !== undefined ? 'Precio a mano' : null;
    return `Descuento ${formatearCantidad(d.porcentaje)} % (${d.tipo})`;
  }

  protected pideAutorizacion(l: LineaCapturada): boolean {
    return (this.carrito.calculada(l.lineaId)?.requiereAutorizacion?.length ?? 0) > 0;
  }

  protected faltanteDe(l: LineaCapturada): number | null {
    const f = this.carrito.calculada(l.lineaId)?.faltante?.cantidad;
    return f !== undefined && esMayor(f, 0) && !l.faltante ? f : null;
  }

  protected async ajustar(l: LineaCapturada): Promise<void> {
    const permisos = this.sesion.permisos();
    const datos: DatosDeAjuste = {
      nombre: l.nombre,
      puedeDescuento: tienePermiso(permisos, PERMISOS_VEN.descuentoManual),
      puedePrecio: tienePermiso(permisos, PERMISOS_VEN.precioManual),
      ...(l.precioManual !== undefined ? { precioManual: l.precioManual } : {}),
      ...(l.descuentoManual !== undefined ? { descuentoManual: l.descuentoManual } : {}),
    };
    const ref = this.superposicion.abrirDialogo<ResultadoDeAjuste, DatosDeAjuste>(DialogoDeAjuste, {
      titulo: 'Descuento o precio a mano',
      datos,
    });
    const r = await firstResult(ref.cerrado);
    if (r) this.carrito.fijarAjuste(l.lineaId, r);
    this.volverABusqueda();
  }

  /** `Alt+D`: «Descuento o precio» de la última línea, con las mismas condiciones que su botón. */
  protected async ajustarUltima(): Promise<void> {
    const l = this.carrito.lineas().at(-1);
    if (!l || !this.puedeAjustar() || l.cotizacionLineaId || this.carrito.congelado()) return;
    await this.ajustar(l);
  }

  protected async elegirCliente(): Promise<void> {
    if (this.carrito.congelado()) return;
    const ref = this.superposicion.abrirDialogo<ResultadoDeCliente>(DialogoDeCliente, {
      titulo: 'Cliente',
    });
    const r = await firstResult(ref.cerrado);
    if (r) this.carrito.fijarCliente(r.cliente);
    this.volverABusqueda();
  }

  protected async cancelarVenta(): Promise<void> {
    const ok = await confirmar(this.superposicion, {
      titulo: 'Cancelar la venta',
      mensaje: 'Se borra todo lo capturado en este ticket. ¿Cancelar la venta?',
      textoConfirmar: 'Cancelar venta',
      destructiva: true,
    });
    if (!ok) {
      this.volverABusqueda();
      return;
    }
    this.empezarTicketNuevo();
    this.noAgregados.set([]);
    this.errorDeAccion.set(null);
    this.diferenciaDeTotal.set(null);
    this.busqueda()?.enfocar();
  }

  // ---- ticket ----

  /**
   * UNA sola operación para empezar un ticket nuevo: vacía el ticket y la cola de lectura (con sus búsquedas en curso).
   * Cancelar, dejar en espera, cobrar, cambiar de persona y salir de la sesión pasan por aquí; aun así la cola descarta por
   * identidad todo resultado de un ticket que ya no es el actual.
   */
  private empezarTicketNuevo(): void {
    this.cola.vaciar();
    this.carrito.limpiar();
    this.cola.vaciar();
    this.olvidarCantidades();
    this.motivoDicho.set(null);
  }

  /** Carga una venta recuperada como ticket nuevo: lo que había en vuelo no entra a ella. */
  private cargarTicket(v: VentaEnEspera): void {
    this.cola.vaciar();
    this.carrito.restaurar(v);
    this.cola.vaciar();
    this.olvidarCantidades();
  }

  // ---- cotizaciones (IT-042; SPEC-VEN-002) ----

  /** Convertir: se avisa ANTES (vencida, precios cambiados, sin existencia) y la persona decide; los precios los calcula el servidor. */
  private async convertirCotizacion(id: string): Promise<void> {
    if (!this.puedeVender()) return;
    const contexto = await this.sesion.contextoDeSesion();
    const hoy = hoyEnZona(contexto?.sucursal.zonaHoraria);
    const r = await prepararConversion(this.cotizaciones, this.ventas, id, hoy);
    if (r.tipo === 'error') {
      this.errorDeAccion.set(r.error);
      return;
    }
    const datos: DatosDelAvisoDeConversion = {
      aviso: r.aviso,
      moneda: r.tipo === 'lista' ? r.prep.calculo.moneda : r.cotizacion.moneda,
    };
    const ref = this.superposicion.abrirDialogo<DecisionDeConversion, DatosDelAvisoDeConversion>(
      AvisoConversion,
      { titulo: `Cotización ${r.aviso.folio}`, datos, ancho: 'amplio' },
    );
    const d = await firstResult(ref.cerrado);
    if (d === 'convertir' && r.tipo === 'lista') {
      const nombres = new Map(
        r.cotizacion.lineas.map((l) => [l.conceptoId, { codigo: l.codigo, nombre: l.descripcion }]),
      );
      this.carrito.cargarParaConvertir(
        r.prep,
        r.cotizacion.cliente,
        nombres,
        r.cotizacion.unidadId ?? null,
      );
    } else if (d === 'hoy') this.carrito.cargarConPreciosDeHoy(r.cotizacion);
    this.busqueda()?.enfocar();
  }

  private async corregirCotizacion(id: string): Promise<void> {
    if (!this.puedeCotizar()) return;
    const r = await this.cotizaciones.obtener(id);
    if (!r.ok) {
      this.errorDeAccion.set(r.error);
      return;
    }
    if (r.valor.estado !== 'abierta' || r.valor.conversiones.length > 0) {
      const codigo =
        r.valor.conversiones.length > 0
          ? 'ven.cotizacion.con_conversiones'
          : 'ven.cotizacion.transicion_invalida';
      this.errorDeAccion.set({
        clase: 'conflicto',
        codigo,
        mensaje: MENSAJES_COTIZACION[codigo] ?? codigo,
        recargar: false,
      });
      return;
    }
    this.carrito.cargarParaEditar(r.valor);
  }

  protected get puedeGuardarCotizacion(): boolean {
    return (
      this.puedeCotizar() &&
      this.carrito.listoParaCobrar() &&
      !this.hayCantidadInvalida() &&
      !this.cola.ocupada() &&
      !this.carrito.congelado() &&
      !this.guardandoCotizacion() &&
      this.carrito.origen()?.modo !== 'conversion'
    );
  }

  /** Guarda (o corrige) la cotización con la misma clave en cada reintento; `totalEsperado` es el del servidor. */
  protected async guardarCotizacion(): Promise<void> {
    if (!this.puedeGuardarCotizacion) return;
    const cliente = this.carrito.cliente();
    const total = this.carrito.total();
    if (total === null) return;
    if (!cliente) {
      const codigo = 'ven.cotizacion.publico_general_no_permitido';
      this.errorDeAccion.set({
        clase: 'regla',
        codigo,
        mensaje: MENSAJES_COTIZACION[codigo] ?? codigo,
        recargar: false,
      });
      return;
    }
    this.errorDeAccion.set(null);
    this.unidadRechazada.set(null);
    this.noAgregados.set([]);
    this.guardandoCotizacion.set(true);
    this.carrito.congelado.set(true);
    try {
      await this.enviarCotizacion(cliente.id, total);
    } finally {
      this.guardandoCotizacion.set(false);
    }
  }

  private async enviarCotizacion(clienteId: string, total: number): Promise<void> {
    const ticket = this.carrito.documentoId();
    const origen = this.carrito.origen();
    const lineas = this.carrito.lineasDeCotizacion();
    const unidadId = this.carrito.unidadId();
    const r =
      origen?.modo === 'edicion'
        ? await this.guardarCorreccion(origen.cotizacionId, {
            ...(clienteId !== origen.clienteId ? { clienteId } : {}),
            ...(unidadId !== (origen.unidadId ?? null) ? { unidadId } : {}),
            ...this.carrito.contextoAlCorregir(),
            lineas,
            totalEsperado: total,
            version: origen.version ?? 0,
          })
        : await this.guardarNueva({
            cotizacionId: this.carrito.cotizacionNuevaId(),
            clienteId,
            ...(unidadId ? { unidadId } : {}),
            ...this.carrito.contextoAlCrear(),
            lineas,
            totalEsperado: total,
          });
    // El ticket ya es otro (cambió la persona): la respuesta no le toca.
    if (ticket !== this.carrito.documentoId()) return;
    if (!r.ok) {
      if (r.error.codigo === 'ven.cotizacion.ya_creada') {
        // El servidor la tiene con OTRO contenido (el de un envío cuya respuesta se perdió): lo de pantalla no está guardado.
        const folio = String(r.error.cuerpo?.['folio'] ?? '');
        this.errorDeAccion.set({
          ...r.error,
          mensaje: `La cotización ${folio} ya quedó guardada con el contenido anterior. Lo que cambiaste no está en ella y sigue en este ticket: anótalo, cancela esta venta, abre la cotización desde Cotizaciones y corrígela.`,
        });
        return;
      }
      if (
        r.error.codigo === 'ven.cotizacion.unidad_no_valida' &&
        unidadId &&
        this.puedeElegirUnidad()
      )
        this.unidadRechazada.set({ id: unidadId, mensaje: r.error.mensaje });
      else this.errorDeAccion.set(r.error);
      if (r.error.codigo === 'core.version_obsoleta' && origen)
        await this.corregirCotizacion(origen.cotizacionId);
      return;
    }
    this.alGuardarCotizacion(r.valor.id, r.valor.folio);
  }

  private guardarNueva(c: CrearCotizacionPeticion) {
    return this.intentoDeCotizacion.ejecutar(c, (k) => this.cotizaciones.crear(c, k));
  }

  private guardarCorreccion(id: string, c: EditarCotizacionPeticion) {
    return this.intentoDeCotizacion.ejecutar(c, (k) => this.cotizaciones.editar(id, c, k));
  }

  private alGuardarCotizacion(id: string, folio: string): void {
    this.empezarTicketNuevo();
    this.cotizacionGuardada.set({ id, folio });
    this.notificaciones.mostrar('Cotización guardada');
    this.busqueda()?.enfocar();
  }

  protected async descargarPdf(c: { id: string; folio: string }): Promise<void> {
    const e = await descargarPdfDeCotizacion(this.cotizaciones, c.id, c.folio, this.documento);
    this.errorDeAccion.set(e);
  }

  // ---- en espera ----

  protected async guardarEnEspera(): Promise<void> {
    if ((!this.carrito.hayCaptura() && !this.cola.ocupada()) || this.carrito.congelado()) return;
    if (this.guardandoEspera) return;
    if (this.carrito.origen()) {
      this.errorDeAccion.set({
        clase: 'regla',
        mensaje:
          'Un ticket que viene de una cotización no se deja en espera: termínalo o cancélalo.',
        recargar: false,
      });
      return;
    }
    const ticket = this.carrito.documentoId();
    this.guardandoEspera = true;
    try {
      // Con códigos todavía en camino se espera a que terminen (cada búsqueda tiene su tope de tiempo): nada se pierde.
      await this.cola.alTerminar();
      if (ticket !== this.carrito.documentoId()) return;
      if (this.cola.porAtender().length > 0) {
        this.errorDeAccion.set({
          clase: 'regla',
          mensaje:
            'Hay códigos sin agregar (sin resultado, con varios o con error). Atiéndelos o descártalos antes de dejar la venta en espera: no se pierde ninguno sin decirlo.',
          recargar: false,
        });
        return;
      }
      await this.guardarEnEsperaYa();
    } finally {
      this.guardandoEspera = false;
    }
  }

  private async guardarEnEsperaYa(): Promise<void> {
    if (!this.carrito.hayCaptura()) return;
    if (this.hayCantidadInvalida()) {
      this.errorDeAccion.set({
        clase: 'regla',
        mensaje: CORRIGE_LAS_CANTIDADES,
        recargar: false,
      });
      return;
    }
    const contexto = this.carrito.contexto();
    if (contexto) {
      const ticket = this.carrito.documentoId();
      const ok = await confirmar(this.superposicion, {
        titulo: 'Dejar en espera sin el contexto',
        mensaje: `La venta en espera no guarda el contexto de la búsqueda («${contexto.texto}»). Al recuperarla ya no estará. ¿Dejarla en espera?`,
        textoConfirmar: 'Dejar en espera',
      });
      if (!ok || ticket !== this.carrito.documentoId() || this.carrito.congelado()) {
        this.volverABusqueda();
        return;
      }
    }
    const cliente = this.carrito.cliente();
    const cuerpo: DatosDeVentaEnEspera = {
      id: this.esperaId,
      ...(cliente ? { etiqueta: cliente.nombre, clienteId: cliente.id } : {}),
      lineas: this.carrito.lineas().map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        ...(l.precioManual !== undefined ? { precioManual: l.precioManual } : {}),
        ...(l.descuentoManual !== undefined ? { descuentoManual: l.descuentoManual } : {}),
      })),
    };
    this.errorDeAccion.set(null);
    const r = await this.intentoDeEspera.ejecutar(cuerpo, (k) =>
      this.pos.guardarEnEspera(cuerpo, k),
    );
    if (!r.ok) {
      this.errorDeAccion.set(r.error);
      return;
    }
    this.esperaId = uuidV7();
    this.empezarTicketNuevo();
    this.notificaciones.mostrar('Venta en espera');
    this.busqueda()?.enfocar();
  }

  protected async verEnEspera(): Promise<void> {
    if (this.carrito.hayCaptura() || this.cola.ocupada()) {
      this.errorDeAccion.set({
        clase: 'regla',
        mensaje:
          'Ya hay una venta en curso. Cóbrala, déjala en espera o cancélala antes de recuperar otra.',
        recargar: false,
      });
      return;
    }
    const ref = this.superposicion.abrirDialogo<VentaEnEspera>(DialogoDeEspera, {
      titulo: 'Ventas en espera',
      ancho: 'amplio',
    });
    const v = await firstResult(ref.cerrado);
    if (v) this.cargarTicket(v);
    this.volverABusqueda();
  }

  private async recuperarDeEspera(id: string): Promise<void> {
    if (this.carrito.hayCaptura()) return;
    const r = await this.pos.recuperarDeEspera(id);
    if (r.ok) this.cargarTicket(r.valor);
    else
      this.errorDeAccion.set(
        r.error.clase === 'no-existe'
          ? { ...r.error, mensaje: 'Otra terminal ya recuperó esa venta en espera.' }
          : r.error,
      );
  }

  // ---- cobro ----

  protected cobrar(): void {
    this.motivoDicho.set(null);
    if (this.cola.ocupada()) {
      this.errorDeAccion.set({
        clase: 'regla',
        mensaje: 'Hay códigos sin terminar de agregar o sin atender. Resuélvelos antes de cobrar.',
        recargar: false,
      });
      return;
    }
    // Sin pestaña ya lo dice su propio aviso.
    if (this.sinPestana()) return;
    const motivo = this.motivoSinCobro();
    if (motivo !== null) {
      this.motivoDicho.set(motivo);
      return;
    }
    if (!this.cobrable()) return;
    const total = this.carrito.total();
    if (total === null) return;
    this.errorDeAccion.set(null);
    this.diferenciaDeTotal.set(null);
    // El rechazo de un envío anterior (p. ej. el del crédito excedido) no se enseña en este cobro.
    if (this.controlador.fase() === 'captura') this.controlador.nuevaVenta();
    const datos: DatosDelDialogoDeCobro = {
      controlador: this.controlador,
      total,
      moneda: this.moneda(),
      etiquetaTotal: 'Total',
      parcial: false,
      esVenta: true,
      enviar: async (pagos) => {
        const base = this.carrito.peticionDeVenta();
        if (!base) return;
        const antes = base.totalEsperado;
        await this.controlador.cobrarVenta({ ...base, pagos });
        if (await this.atenderRechazo(antes)) ref.cerrar();
      },
      imprimir: (id) => this.imprimir(id),
    };
    const ref = this.superposicion.abrirDialogo<'nueva', DatosDelDialogoDeCobro>(CobroDialogo, {
      titulo: 'Cobrar',
      datos,
      ancho: 'amplio',
    });
    void firstResult(ref.cerrado).then(() => {
      // Cerrar el diálogo con la venta registrada es empezar otra; con un envío sin respuesta no se pierde nada.
      if (this.controlador.fase() === 'registrado') this.controlador.nuevaVenta();
      if (this.errorDeUnidad() !== null) this.enfocarUnidad();
      else this.busqueda()?.enfocar();
    });
  }

  protected async dejarPendiente(): Promise<void> {
    if (!this.cobrable()) return;
    const base = this.carrito.peticionDeVenta();
    if (!base) return;
    this.errorDeAccion.set(null);
    await this.controlador.dejarPendiente(base);
    await this.atenderYVolver(base.totalEsperado);
  }

  /**
   * Cobrar aplicando anticipos (SPEC-VEN-003 §5.1, T7): tres llamadas completas, confirmar pendiente, aplicar y cobrar el
   * resto. Si algo falla o se cierra, el documento queda pendiente de cobro y se retoma desde Pendientes.
   */
  protected async cobrarConAnticipo(): Promise<void> {
    const cliente = this.carrito.cliente();
    if (this.sinPestana() || !cliente || !this.puedeCobrarConAnticipo() || !this.cobrable()) return;
    if (!this.conexion.puedeCobrar()) return;
    const base = this.carrito.peticionDeVenta();
    if (!base) return;
    const moneda = this.moneda();
    this.errorDeAccion.set(null);
    await this.controlador.dejarPendiente(base);
    await this.atenderRechazo(base.totalEsperado, false);
    if (this.errorDeUnidad() !== null) this.enfocarUnidad();
    const hecho =
      this.controlador.resuelto()?.documentoId === base.documentoId
        ? this.controlador.resuelto()
        : this.ultima();
    if (hecho?.documentoId !== base.documentoId) return;
    const seguir = await abrirAplicarAnticipo(this.superposicion, {
      documentoId: base.documentoId,
      folio: hecho.folio,
      clienteId: cliente.id,
    });
    if (!seguir) {
      this.busqueda()?.enfocar();
      return;
    }
    this.controlador.nuevaVenta();
    const datos: DatosDelDialogoDeCobro = {
      controlador: this.controlador,
      total: seguir.cobrar,
      moneda,
      etiquetaTotal: `Por cobrar de ${hecho.folio}`,
      parcial: true,
      esVenta: true,
      enviar: async (pagos) => {
        await this.controlador.cobrarDocumento({
          documentoTipo: 'ven.documento',
          documentoId: base.documentoId,
          pagos,
        });
      },
      imprimir: (id) => this.imprimir(id),
    };
    const ref = this.superposicion.abrirDialogo<'nueva', DatosDelDialogoDeCobro>(CobroDialogo, {
      titulo: `Cobrar ${hecho.folio}`,
      datos,
      ancho: 'amplio',
    });
    await firstResult(ref.cerrado);
    if (this.controlador.fase() === 'registrado') this.controlador.nuevaVenta();
    this.busqueda()?.enfocar();
  }

  /** Venta a crédito (SPEC-VEN-001 §6.1): el cuerpo lleva `aCredito`; no se abre el cobro. El 428 lo atiende el interceptor. */
  protected async venderACredito(): Promise<void> {
    if (this.sinPestana() || !this.puedeVenderACredito()) return;
    this.carrito.aCredito.set(true);
    const base = this.carrito.peticionDeVenta();
    if (!base) return;
    this.errorDeAccion.set(null);
    this.enviadaACredito.set({ documentoId: base.documentoId, clienteId: base.clienteId });
    await this.controlador.venderACredito(base);
    if (this.controlador.fase() !== 'registrado') this.carrito.aCredito.set(false);
    await this.atenderYVolver(base.totalEsperado);
  }

  /** Lo enviado sin diálogo de cobro: con faltantes el foco es de ese diálogo; si no, vuelve a la búsqueda. */
  private async atenderYVolver(totalQueSeVio: number): Promise<void> {
    const faltantes = this.controlador.error()?.codigo === CODIGO_FALTANTE;
    await this.atenderRechazo(totalQueSeVio, false);
    if (this.errorDeUnidad() !== null) this.enfocarUnidad();
    else if (!faltantes) this.volverABusqueda();
  }

  /** Tras el 422 de la unidad el foco va al selector, ya pintado. */
  private enfocarUnidad(): void {
    afterNextRender(() => this.selectorDeUnidad()?.enfocar(), { injector: this.inyector });
  }

  /**
   * SPEC-VEN-004 §5: la unidad falta, no es del cliente o está inactiva. Nada se registró: el ticket se conserva y el
   * error se enseña en el selector. Sin permiso de consultar terceros no hay selector (IT-612 D3): se dice en la pantalla.
   */
  private atenderUnidad(e: ErrorDeApi): void {
    this.controlador.cancelarEnvio();
    if (this.puedeElegirUnidad() && this.carrito.cliente()) {
      this.errorDeAccion.set(null);
      this.unidadRechazada.set({
        id: this.carrito.unidadId(),
        mensaje: e.mensaje,
        clienteId: this.carrito.cliente()?.id,
      });
      return;
    }
    this.errorDeAccion.set({
      ...e,
      mensaje: `${e.mensaje} Para elegirla hace falta el permiso «Consultar terceros» (ter.tercero.consultar).`,
    });
  }

  /**
   * El servidor rechazó la venta con algo que se resuelve en esta pantalla. Devuelve `true` si hay que cerrar el diálogo de
   * cobro: el total cambió (se explica y se muestra el cálculo nuevo) o hay faltantes (se decide qué hacer con cada uno).
   */
  private async atenderRechazo(totalQueSeVio: number, enDialogo = true): Promise<boolean> {
    const e = this.controlador.error();
    if (!e) return false;
    if (e.codigo === CODIGO_DESACTUALIZADO) {
      const calculo = e.cuerpo?.['calculo'] as CalculoDePrecios | undefined;
      this.controlador.cancelarEnvio();
      if (calculo) {
        this.diferenciaDeTotal.set({ antes: totalQueSeVio, despues: calculo.totales.total });
        this.carrito.aceptarCalculo(calculo);
      } else {
        await this.carrito.recalcular();
      }
      return true;
    }
    if (e.codigo && CODIGOS_DE_UNIDAD.has(e.codigo)) {
      this.atenderUnidad(e);
      return true;
    }
    if (e.codigo === CODIGO_FALTANTE) {
      const lineas = (e.cuerpo?.['lineas'] as readonly LineaConFaltante[] | undefined) ?? [];
      this.controlador.cancelarEnvio();
      void this.decidirFaltantes(lineas);
      return true;
    }
    // En el diálogo de cobro el error se ve ahí; fuera de él (pendiente, crédito) se dice en la pantalla.
    this.errorDeAccion.set(enDialogo && this.controlador.fase() === 'captura' ? null : e);
    return false;
  }

  private async decidirFaltantes(lineas: readonly LineaConFaltante[]): Promise<void> {
    const datos: DatosDeFaltantes = {
      lineas: lineas.map((l) => ({
        ...l,
        nombre: this.carrito.lineas().find((x) => x.lineaId === l.lineaId)?.nombre ?? l.conceptoId,
      })),
    };
    const ref = this.superposicion.abrirDialogo<DecisionesDeFaltante, DatosDeFaltantes>(
      DialogoDeFaltantes,
      { titulo: 'Productos sin existencia suficiente', datos, ancho: 'amplio' },
    );
    const decisiones = await firstResult(ref.cerrado);
    this.volverABusqueda();
    if (!decisiones) return;
    this.olvidarCantidades();
    for (const l of lineas) {
      const d = decisiones[l.lineaId];
      if (d === 'quitar') this.carrito.quitar(l.lineaId);
      else if (d === 'venderDisponible') {
        // El total cambia: se vende lo disponible y el servidor vuelve a calcular (no se calcula aquí).
        if (esMayor(l.disponible, 0)) this.carrito.cambiarCantidad(l.lineaId, l.disponible);
        else this.carrito.quitar(l.lineaId);
      } else if (d === 'autorizarNegativo') this.carrito.fijarFaltante(l.lineaId, d);
    }
  }

  // ---- comprobante ----

  protected yaImpreso(id: string): boolean {
    return this.impresos.has(id);
  }

  protected imprimirUltima(): void {
    const u = this.ultima();
    if (u) this.imprimir(u.documentoId);
  }

  /** La primera impresión no es copia; toda otra es reimpresión y queda en bitácora. */
  private imprimir(documentoId: string): void {
    const copia = this.impresos.has(documentoId);
    this.impresos.add(documentoId);
    abrirComprobante(this.superposicion, documentoId, copia);
  }
}

import type { Observable } from 'rxjs';
import { firstValueFrom } from 'rxjs';
async function firstResult<R>(o: Observable<R | undefined>): Promise<R | undefined> {
  return firstValueFrom(o);
}
