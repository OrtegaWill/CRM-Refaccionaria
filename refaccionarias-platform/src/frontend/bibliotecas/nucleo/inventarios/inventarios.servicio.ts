import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ENTORNO } from '../configuracion/entorno';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { MENSAJES_INV } from './inventarios.mensajes';
import type {
  Ajuste,
  Almacen,
  Apertura,
  ConsultaDeTraspasosEntrantes,
  ExistenciaRed,
  RecepcionDeEntrante,
  TraspasoEntrante,
  AutorizacionDeConteo,
  CambioDeAlmacen,
  CambioDeProductoAlmacen,
  CambioDeUbicacion,
  CapturaDeConteo,
  ConsultaDeAjustes,
  ConsultaDeConteos,
  ConsultaDeMovimientos,
  ConsultaDeNegativos,
  ConsultaDeProductosAlmacen,
  ConsultaDeReservas,
  ConsultaDeResurtido,
  ConsultaDeSaldos,
  ConsultaDeSolicitudesRed,
  ConsultaDeTraspasos,
  DatosDeSolicitudRed,
  SolicitudRed,
  SucursalDeRed,
  ConsultaDeValuacion,
  ConsultaSinMovimiento,
  Conteo,
  DatosDeAjusteNuevo,
  DatosDeAlmacen,
  DatosDeConteoNuevo,
  DatosDeMovimientoManual,
  DatosDeTraspasoNuevo,
  DatosDeUbicacion,
  EnvioDeTraspaso,
  Movimiento,
  Negativo,
  ProductoAlmacen,
  RecepcionDeTraspaso,
  RenglonSinMovimiento,
  Reserva,
  Saldo,
  SugerenciaDeResurtido,
  Traspaso,
  Ubicacion,
  Valuacion,
  LineaARecalcular,
  Recalculo,
  VerificacionConsultada,
} from './inventarios.tipos';

/** Un segmento de la ruta: se codifica para que un id raro no cambie la ruta. */
const seg = encodeURIComponent;

/**
 * Cliente de la API de INV (IT-030; SPEC-INV-001 §5.1 y SPEC-INV-002 §5.1). Una petición por método, con el contrato
 * exacto: `PUT` y acciones con `version` en el cuerpo, listas con `datos`, toda escritura con `Idempotency-Key`.
 * Empresa y sucursal salen de la sesión. No hay `DELETE` de nada ni `PUT` de movimientos, saldos ni reservas: la
 * interfaz solo crea documentos (regla dura 5, BR-INV-001). Un 428 (negativo, límite de autorización) lo atiende el
 * interceptor, que abre el diálogo y reenvía con `autorizacionId` y la misma clave.
 */
@Injectable({ providedIn: 'root' })
export class InventariosServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/inv`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_INV);
  }

  private lista<T>(
    ruta: string,
    c: { pagina: number; tamano: number },
    filtros: Record<string, string | number | boolean | null | undefined>,
  ): Promise<ResultadoApi<Pagina<T>>> {
    return this.llamar(
      this.http.get<Pagina<T>>(`${this.base}/${ruta}`, { params: parametros(c, filtros) }),
    );
  }

  private accion<T>(
    ruta: string,
    id: string,
    nombre: string,
    cuerpo: object,
    clave: string,
  ): Promise<ResultadoApi<T>> {
    return this.llamar(
      this.http.post<T>(`${this.base}/${ruta}/${seg(id)}/${nombre}`, cuerpo, conClave(clave)),
    );
  }

  // ---- almacenes y ubicaciones ----

  /** Leer almacenes pide `inv.existencia.consultar` (DEC-122, punto 4). */
  listarAlmacenes(c: {
    pagina: number;
    tamano: number;
    activo?: boolean | null;
    tipo?: string | null;
  }): Promise<ResultadoApi<Pagina<Almacen>>> {
    return this.lista('almacenes', c, { activo: c.activo, tipo: c.tipo });
  }

  crearAlmacen(d: DatosDeAlmacen, clave: string): Promise<ResultadoApi<Almacen>> {
    return this.llamar(this.http.post<Almacen>(`${this.base}/almacenes`, d, conClave(clave)));
  }

  editarAlmacen(id: string, c: CambioDeAlmacen, clave: string): Promise<ResultadoApi<Almacen>> {
    return this.llamar(
      this.http.put<Almacen>(`${this.base}/almacenes/${seg(id)}`, c, conClave(clave)),
    );
  }

  listarUbicaciones(c: {
    pagina: number;
    tamano: number;
    almacenId?: string | null;
    padreId?: string | null;
    activo?: boolean | null;
  }): Promise<ResultadoApi<Pagina<Ubicacion>>> {
    return this.lista('ubicaciones', c, {
      almacenId: c.almacenId,
      padreId: c.padreId,
      activo: c.activo,
    });
  }

  crearUbicacion(d: DatosDeUbicacion, clave: string): Promise<ResultadoApi<Ubicacion>> {
    return this.llamar(this.http.post<Ubicacion>(`${this.base}/ubicaciones`, d, conClave(clave)));
  }

  editarUbicacion(
    id: string,
    c: CambioDeUbicacion,
    clave: string,
  ): Promise<ResultadoApi<Ubicacion>> {
    return this.llamar(
      this.http.put<Ubicacion>(`${this.base}/ubicaciones/${seg(id)}`, c, conClave(clave)),
    );
  }

  // ---- saldos, kardex y movimiento manual ----

  listarSaldos(c: ConsultaDeSaldos): Promise<ResultadoApi<Pagina<Saldo>>> {
    return this.lista('saldos', c, {
      conceptoId: c.conceptoId,
      almacenId: c.almacenId,
      q: c.q,
      soloConExistencia: c.soloConExistencia ? true : undefined,
    });
  }

  listarMovimientos(c: ConsultaDeMovimientos): Promise<ResultadoApi<Pagina<Movimiento>>> {
    return this.lista('movimientos', c, {
      conceptoId: c.conceptoId,
      almacenId: c.almacenId,
      desde: c.desde,
      hasta: c.hasta,
      tipo: c.tipo,
      orden: c.orden,
    });
  }

  /** Puede responder 428 (salida sin disponible con el negativo permitido): lo atiende el interceptor. */
  registrarMovimiento(
    d: DatosDeMovimientoManual,
    clave: string,
  ): Promise<ResultadoApi<Movimiento>> {
    return this.llamar(this.http.post<Movimiento>(`${this.base}/movimientos`, d, conClave(clave)));
  }

  // ---- apertura ----

  /** Multiparte con `archivo`, `almacenId` y `simular` (obligatorio); aplicar exige la `huella` de la simulación. */
  cargarApertura(
    archivo: File,
    almacenId: string,
    simular: boolean,
    clave: string,
    huella?: string,
  ): Promise<ResultadoApi<Apertura>> {
    const datos = new FormData();
    datos.append('archivo', archivo, archivo.name);
    datos.append('almacenId', almacenId);
    datos.append('simular', String(simular));
    if (huella) datos.append('huella', huella);
    return this.llamar(this.http.post<Apertura>(`${this.base}/aperturas`, datos, conClave(clave)));
  }

  /** `GET /inv/aperturas/plantilla`: CSV con BOM, solo con los encabezados (DEC-129, punto 5). */
  descargarPlantillaDeApertura(): Promise<ResultadoApi<Blob>> {
    return this.llamar(this.http.get(`${this.base}/aperturas/plantilla`, { responseType: 'blob' }));
  }

  // ---- reservas, negativos y valuación ----

  listarReservas(c: ConsultaDeReservas): Promise<ResultadoApi<Pagina<Reserva>>> {
    return this.lista('reservas', c, {
      conceptoId: c.conceptoId,
      almacenId: c.almacenId,
      estado: c.estado,
      origenTipo: c.origenTipo,
      origenId: c.origenId,
      vencidas: c.vencidas ? true : undefined,
    });
  }

  /** No hay `POST` de reserva por HTTP: reservar es solo el contrato en proceso. */
  liberarReserva(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Reserva>> {
    return this.accion('reservas', id, 'liberar', { motivo, version }, clave);
  }

  listarNegativos(c: ConsultaDeNegativos): Promise<ResultadoApi<Pagina<Negativo>>> {
    return this.lista('negativos', c, {
      estado: c.estado,
      conceptoId: c.conceptoId,
      almacenId: c.almacenId,
    });
  }

  /** Solo con `cat.costo.consultar`. */
  obtenerValuacion(c: ConsultaDeValuacion): Promise<ResultadoApi<Valuacion>> {
    return this.llamar(
      this.http.get<Valuacion>(`${this.base}/valuacion`, {
        params: parametros(c, {
          fecha: c.fecha,
          almacenId: c.almacenId,
          conceptoId: c.conceptoId,
          categoriaId: c.categoriaId,
        }),
      }),
    );
  }

  // ---- conteos ----

  listarConteos(c: ConsultaDeConteos): Promise<ResultadoApi<Pagina<Conteo>>> {
    return this.lista('conteos', c, {
      almacenId: c.almacenId,
      estado: c.estado,
      desde: c.desde,
      hasta: c.hasta,
    });
  }

  /** `q` busca por código, código de barras o nombre dentro del conteo, sin pedir el catálogo (DEC-129, punto 4). */
  obtenerConteo(
    id: string,
    p: { pagina: number; tamano: number; q?: string },
  ): Promise<ResultadoApi<Conteo>> {
    return this.llamar(
      this.http.get<Conteo>(`${this.base}/conteos/${seg(id)}`, {
        params: parametros(p, { q: p.q }),
      }),
    );
  }

  abrirConteo(d: DatosDeConteoNuevo, clave: string): Promise<ResultadoApi<Conteo>> {
    return this.llamar(this.http.post<Conteo>(`${this.base}/conteos`, d, conClave(clave)));
  }

  capturarConteo(
    id: string,
    lineas: readonly CapturaDeConteo[],
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Conteo>> {
    return this.accion('conteos', id, 'capturar', { lineas, version }, clave);
  }

  cerrarConteo(id: string, version: number, clave: string): Promise<ResultadoApi<Conteo>> {
    return this.accion('conteos', id, 'cerrar', { version }, clave);
  }

  /** Puede responder 428 (límite del autorizador): lo atiende el interceptor. */
  autorizarConteo(
    id: string,
    c: AutorizacionDeConteo,
    clave: string,
  ): Promise<ResultadoApi<Conteo>> {
    return this.accion('conteos', id, 'autorizar', c, clave);
  }

  cancelarConteo(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Conteo>> {
    return this.accion('conteos', id, 'cancelar', { motivo, version }, clave);
  }

  // ---- ajustes ----

  listarAjustes(c: ConsultaDeAjustes): Promise<ResultadoApi<Pagina<Ajuste>>> {
    return this.lista('ajustes', c, {
      estado: c.estado,
      clase: c.clase,
      almacenId: c.almacenId,
      conceptoId: c.conceptoId,
      desde: c.desde,
      hasta: c.hasta,
    });
  }

  obtenerAjuste(id: string): Promise<ResultadoApi<Ajuste>> {
    return this.llamar(this.http.get<Ajuste>(`${this.base}/ajustes/${seg(id)}`));
  }

  solicitarAjuste(d: DatosDeAjusteNuevo, clave: string): Promise<ResultadoApi<Ajuste>> {
    return this.llamar(this.http.post<Ajuste>(`${this.base}/ajustes`, d, conClave(clave)));
  }

  /** Puede responder 428 (límite por cantidad o valor): lo atiende el interceptor. */
  autorizarAjuste(
    id: string,
    version: number,
    clave: string,
    motivo?: string,
  ): Promise<ResultadoApi<Ajuste>> {
    return this.accion(
      'ajustes',
      id,
      'autorizar',
      { ...(motivo ? { motivo } : {}), version },
      clave,
    );
  }

  rechazarAjuste(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Ajuste>> {
    return this.accion('ajustes', id, 'rechazar', { motivo, version }, clave);
  }

  // ---- traspasos ----

  listarTraspasos(c: ConsultaDeTraspasos): Promise<ResultadoApi<Pagina<Traspaso>>> {
    return this.lista('traspasos', c, {
      estado: c.estado,
      almacenOrigenId: c.almacenOrigenId,
      almacenDestinoId: c.almacenDestinoId,
      desde: c.desde,
      hasta: c.hasta,
      destino: c.destino,
    });
  }

  obtenerTraspaso(id: string): Promise<ResultadoApi<Traspaso>> {
    return this.llamar(this.http.get<Traspaso>(`${this.base}/traspasos/${seg(id)}`));
  }

  solicitarTraspaso(d: DatosDeTraspasoNuevo, clave: string): Promise<ResultadoApi<Traspaso>> {
    return this.llamar(this.http.post<Traspaso>(`${this.base}/traspasos`, d, conClave(clave)));
  }

  autorizarTraspaso(id: string, version: number, clave: string): Promise<ResultadoApi<Traspaso>> {
    return this.accion('traspasos', id, 'autorizar', { version }, clave);
  }

  rechazarTraspaso(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Traspaso>> {
    return this.accion('traspasos', id, 'rechazar', { motivo, version }, clave);
  }

  enviarTraspaso(id: string, c: EnvioDeTraspaso, clave: string): Promise<ResultadoApi<Traspaso>> {
    return this.accion('traspasos', id, 'enviar', c, clave);
  }

  recibirTraspaso(
    id: string,
    c: RecepcionDeTraspaso,
    clave: string,
  ): Promise<ResultadoApi<Traspaso>> {
    return this.accion('traspasos', id, 'recibir', c, clave);
  }

  cerrarTraspaso(
    id: string,
    version: number,
    clave: string,
    motivo?: string,
  ): Promise<ResultadoApi<Traspaso>> {
    return this.accion(
      'traspasos',
      id,
      'cerrar',
      { ...(motivo ? { motivo } : {}), version },
      clave,
    );
  }

  // ---- solicitudes entre sucursales (IT-455) ----

  /** Pendiente de IT-463: las sucursales activas de la empresa, sin la propia (solo id y nombre). */
  listarSucursalesDeRed(): Promise<ResultadoApi<readonly SucursalDeRed[]>> {
    return this.llamar(this.http.get<readonly SucursalDeRed[]>(`${this.base}/sucursales-red`));
  }

  listarSolicitudesRed(c: ConsultaDeSolicitudesRed): Promise<ResultadoApi<Pagina<SolicitudRed>>> {
    return this.lista('solicitudes-red', c, {
      direccion: c.direccion,
      estado: c.estado,
      desde: c.desde,
      hasta: c.hasta,
    });
  }

  solicitarEnRed(d: DatosDeSolicitudRed, clave: string): Promise<ResultadoApi<SolicitudRed>> {
    return this.llamar(
      this.http.post<SolicitudRed>(`${this.base}/solicitudes-red`, d, conClave(clave)),
    );
  }

  cancelarSolicitudRed(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<SolicitudRed>> {
    return this.accion('solicitudes-red', id, 'cancelar', { motivo, version }, clave);
  }

  rechazarSolicitudRed(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<SolicitudRed>> {
    return this.accion('solicitudes-red', id, 'rechazar', { motivo, version }, clave);
  }

  // ---- recepción y existencia en red (IT-465) ----

  listarTraspasosEntrantes(
    c: ConsultaDeTraspasosEntrantes,
  ): Promise<ResultadoApi<Pagina<TraspasoEntrante>>> {
    return this.lista('traspasos-entrantes', c, { estado: c.estado });
  }

  obtenerTraspasoEntrante(id: string): Promise<ResultadoApi<TraspasoEntrante>> {
    return this.llamar(
      this.http.get<TraspasoEntrante>(`${this.base}/traspasos-entrantes/${seg(id)}`),
    );
  }

  recibirTraspasoEntrante(
    id: string,
    c: RecepcionDeEntrante,
    clave: string,
  ): Promise<ResultadoApi<TraspasoEntrante>> {
    return this.accion('traspasos-entrantes', id, 'recibir', c, clave);
  }

  /** Solo con `conceptoId`: sin él el servidor responde 400. */
  consultarExistenciaRed(conceptoId: string): Promise<ResultadoApi<ExistenciaRed>> {
    return this.llamar(
      this.http.get<ExistenciaRed>(`${this.base}/existencia-red`, {
        params: new HttpParams().set('conceptoId', conceptoId),
      }),
    );
  }

  // ---- mínimos, máximos, resurtido y sin movimiento ----

  listarProductosAlmacen(
    c: ConsultaDeProductosAlmacen,
  ): Promise<ResultadoApi<Pagina<ProductoAlmacen>>> {
    return this.lista('productos-almacen', c, {
      conceptoId: c.conceptoId,
      almacenId: c.almacenId,
      q: c.q,
    });
  }

  /** Crea si no existe (sin `version`) y actualiza si existe (con `version`); no hay `DELETE`. */
  guardarProductoAlmacen(
    c: CambioDeProductoAlmacen,
    clave: string,
  ): Promise<ResultadoApi<ProductoAlmacen>> {
    return this.llamar(
      this.http.put<ProductoAlmacen>(`${this.base}/productos-almacen`, c, conClave(clave)),
    );
  }

  listarResurtido(c: ConsultaDeResurtido): Promise<ResultadoApi<Pagina<SugerenciaDeResurtido>>> {
    return this.lista('resurtido', c, { almacenId: c.almacenId, categoriaId: c.categoriaId });
  }

  listarSinMovimiento(
    c: ConsultaSinMovimiento,
  ): Promise<ResultadoApi<Pagina<RenglonSinMovimiento>>> {
    return this.lista('sin-movimiento', c, {
      dias: c.dias,
      almacenId: c.almacenId,
      categoriaId: c.categoriaId,
    });
  }

  // ---- verificación y recálculo de saldos (H-40) ----

  ultimaVerificacion(): Promise<ResultadoApi<VerificacionConsultada>> {
    return this.llamar(this.http.get<VerificacionConsultada>(`${this.base}/verificaciones/ultima`));
  }

  /** Sin cuerpo: verifica la sucursal de la sesión y no cambia ningún saldo. */
  verificarSaldos(clave: string): Promise<ResultadoApi<VerificacionConsultada>> {
    return this.llamar(
      this.http.post<VerificacionConsultada>(`${this.base}/verificaciones`, null, conClave(clave)),
    );
  }

  /** No manda cantidades: el servidor las suma del origen (BR-INV-002). */
  recalcularSaldos(
    lineas: readonly LineaARecalcular[],
    motivo: string,
    clave: string,
  ): Promise<ResultadoApi<Recalculo>> {
    return this.llamar(
      this.http.post<Recalculo>(
        `${this.base}/verificaciones/recalcular`,
        { lineas, motivo },
        conClave(clave),
      ),
    );
  }
}
