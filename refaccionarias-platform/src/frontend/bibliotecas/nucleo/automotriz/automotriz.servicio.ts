import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ENTORNO } from '../configuracion/entorno';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { MENSAJES_AUT } from './automotriz.mensajes';
import type {
  Aplicacion,
  CambioDeAplicacion,
  CambioDeCruce,
  CambioDeNumeroAlterno,
  CambioDeVinculo,
  Configuracion,
  ConsultaDeAplicaciones,
  ConsultaDeBusqueda,
  ConsultaDeFicha,
  DatosDeAplicacionNueva,
  DatosDeCruceNuevo,
  DatosDeVehiculoDeUnidad,
  DatosDeVinculoNuevo,
  Ficha,
  MarcaDeVehiculo,
  ModeloDeVehiculo,
  NumeroAlterno,
  ParteDeReferencia,
  ReferenciaCruzada,
  RespuestaDeBusqueda,
  TipoDeParte,
  VehiculoDeUnidad,
  VersionDeCatalogo,
  Vinculo,
} from './automotriz.tipos';

/** Un segmento de la ruta: se codifica para que un id raro no cambie la ruta. */
const seg = encodeURIComponent;
type Filtros = Record<string, string | number | boolean | null | undefined>;
interface Paginacion {
  pagina: number;
  tamano: number;
}

/**
 * Cliente de la API de AUT (IT-032; SPEC-AUT-001 §5.1). Una petición por método, con el contrato exacto: `PUT` y
 * acciones con `version` en el cuerpo, listas con `datos`, toda escritura con `Idempotency-Key`. Empresa y sucursal
 * salen de la sesión: ninguna ruta ni cuerpo las lleva. No hay `DELETE` de nada (una aplicación errónea se retira con
 * `estado: "retirada"`). Detrás de la bandera `aut`; nada de AUT vive en las bibliotecas de TER, CAT ni INV.
 */
@Injectable({ providedIn: 'root' })
export class AutomotrizServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/aut`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_AUT);
  }

  private lista<T>(
    ruta: string,
    c: Paginacion,
    filtros: Filtros,
  ): Promise<ResultadoApi<Pagina<T>>> {
    return this.llamar(
      this.http.get<Pagina<T>>(`${this.base}/${ruta}`, { params: parametros(c, filtros) }),
    );
  }

  private crear<T>(ruta: string, cuerpo: object, clave: string): Promise<ResultadoApi<T>> {
    return this.llamar(this.http.post<T>(`${this.base}/${ruta}`, cuerpo, conClave(clave)));
  }

  private editar<T>(
    ruta: string,
    id: string,
    cuerpo: object,
    clave: string,
  ): Promise<ResultadoApi<T>> {
    return this.llamar(
      this.http.put<T>(`${this.base}/${ruta}/${seg(id)}`, cuerpo, conClave(clave)),
    );
  }

  private accion<T>(
    ruta: string,
    id: string,
    nombre: string,
    cuerpo: object,
    clave: string,
  ): Promise<ResultadoApi<T>> {
    return this.crear(`${ruta}/${seg(id)}/${nombre}`, cuerpo, clave);
  }

  // ---- navegación por vehículo (cat.producto.consultar) ----

  listarMarcas(c: Paginacion & { q?: string }): Promise<ResultadoApi<Pagina<MarcaDeVehiculo>>> {
    return this.lista('vehiculos/marcas', c, { q: c.q });
  }

  listarModelos(
    c: Paginacion & { marcaId: string; q?: string },
  ): Promise<ResultadoApi<Pagina<ModeloDeVehiculo>>> {
    return this.lista('vehiculos/modelos', c, { marcaId: c.marcaId, q: c.q });
  }

  listarConfiguraciones(
    c: Paginacion & { modeloId: string; anio?: number | null; region?: string | null },
  ): Promise<ResultadoApi<Pagina<Configuracion>>> {
    return this.lista('vehiculos/configuraciones', c, {
      modeloId: c.modeloId,
      anio: c.anio,
      region: c.region,
    });
  }

  listarTiposDeParte(
    c: Paginacion & { padreId?: string | null; configuracionId?: string | null },
  ): Promise<ResultadoApi<Pagina<TipoDeParte>>> {
    return this.lista('tipos-parte', c, { padreId: c.padreId, configuracionId: c.configuracionId });
  }

  listarPartesDeReferencia(
    c: Paginacion & { q?: string; tipoParteId?: string | null },
  ): Promise<ResultadoApi<Pagina<ParteDeReferencia>>> {
    return this.lista('partes-referencia', c, { q: c.q, tipoParteId: c.tipoParteId });
  }

  // ---- búsqueda y partes por vehículo ----

  buscar(c: ConsultaDeBusqueda): Promise<ResultadoApi<RespuestaDeBusqueda>> {
    const params = parametros(c, {
      q: c.q,
      configuracionId: c.configuracionId,
      tipoParteId: c.tipoParteId,
      marcaId: c.marcaId,
      listaPrecioId: c.listaPrecioId,
      amplia: c.amplia ? true : undefined,
    });
    return this.llamar(this.http.get<RespuestaDeBusqueda>(`${this.base}/busqueda`, { params }));
  }

  partesDeConfiguracion(
    configuracionId: string,
    c: ConsultaDeBusqueda,
  ): Promise<ResultadoApi<RespuestaDeBusqueda>> {
    return this.llamar(
      this.http.get<RespuestaDeBusqueda>(
        `${this.base}/configuraciones/${seg(configuracionId)}/partes`,
        {
          params: parametros(c, {
            tipoParteId: c.tipoParteId,
            marcaId: c.marcaId,
            listaPrecioId: c.listaPrecioId,
          }),
        },
      ),
    );
  }

  ficha(conceptoId: string, c: ConsultaDeFicha = {}): Promise<ResultadoApi<Ficha>> {
    let params = new HttpParams();
    const poner = (k: string, v: string | number | null | undefined) => {
      if (v !== undefined && v !== null && v !== '') params = params.set(k, v);
    };
    poner('configuracionId', c.configuracionId);
    poner('listaPrecioId', c.listaPrecioId);
    poner('aplicacionesPagina', c.aplicacionesPagina);
    poner('aplicacionesTamano', c.aplicacionesTamano);
    return this.llamar(
      this.http.get<Ficha>(`${this.base}/partes/${seg(conceptoId)}/ficha`, { params }),
    );
  }

  // ---- aplicaciones (aut.compatibilidad.revisar) ----

  listarAplicaciones(c: ConsultaDeAplicaciones): Promise<ResultadoApi<Pagina<Aplicacion>>> {
    return this.lista('aplicaciones', c, {
      parteReferenciaId: c.parteReferenciaId,
      configuracionId: c.configuracionId,
      conceptoId: c.conceptoId,
      revisada: c.revisada,
      estado: c.estado,
      versionId: c.versionId,
      origen: c.origen,
    });
  }

  crearAplicacion(d: DatosDeAplicacionNueva, clave: string): Promise<ResultadoApi<Aplicacion>> {
    return this.crear('aplicaciones', d, clave);
  }

  editarAplicacion(
    id: string,
    c: CambioDeAplicacion,
    clave: string,
  ): Promise<ResultadoApi<Aplicacion>> {
    return this.editar('aplicaciones', id, c, clave);
  }

  /** Marca la aplicación como revisada: queda quién y cuándo (BR-AUT-007, §9). */
  revisarAplicacion(
    id: string,
    c: { nota?: string; version: number },
    clave: string,
  ): Promise<ResultadoApi<Aplicacion>> {
    return this.accion('aplicaciones', id, 'revisar', c, clave);
  }

  // ---- referencias cruzadas ----

  listarReferenciasCruzadas(
    c: Paginacion & {
      numero?: string;
      tipo?: string | null;
      estado?: string | null;
      versionId?: string | null;
    },
  ): Promise<ResultadoApi<Pagina<ReferenciaCruzada>>> {
    return this.lista('referencias-cruzadas', c, {
      numero: c.numero,
      tipo: c.tipo,
      estado: c.estado,
      versionId: c.versionId,
    });
  }

  crearReferenciaCruzada(
    d: DatosDeCruceNuevo,
    clave: string,
  ): Promise<ResultadoApi<ReferenciaCruzada>> {
    return this.crear('referencias-cruzadas', d, clave);
  }

  editarReferenciaCruzada(
    id: string,
    c: CambioDeCruce,
    clave: string,
  ): Promise<ResultadoApi<ReferenciaCruzada>> {
    return this.editar('referencias-cruzadas', id, c, clave);
  }

  // ---- vínculos y números alternos ----

  listarVinculos(
    c: Paginacion & { conceptoId?: string | null; parteReferenciaId?: string | null },
  ): Promise<ResultadoApi<Pagina<Vinculo>>> {
    return this.lista('vinculos', c, {
      conceptoId: c.conceptoId,
      parteReferenciaId: c.parteReferenciaId,
    });
  }

  crearVinculo(d: DatosDeVinculoNuevo, clave: string): Promise<ResultadoApi<Vinculo>> {
    return this.crear('vinculos', d, clave);
  }

  editarVinculo(id: string, c: CambioDeVinculo, clave: string): Promise<ResultadoApi<Vinculo>> {
    return this.editar('vinculos', id, c, clave);
  }

  listarNumerosAlternos(
    c: Paginacion & { conceptoId?: string | null; numero?: string },
  ): Promise<ResultadoApi<Pagina<NumeroAlterno>>> {
    return this.lista('numeros-alternos', c, { conceptoId: c.conceptoId, numero: c.numero });
  }

  /** El número normalizado lo calcula el servidor: no se envía. */
  crearNumeroAlterno(
    d: { conceptoId: string; numero: string },
    clave: string,
  ): Promise<ResultadoApi<NumeroAlterno>> {
    return this.crear('numeros-alternos', d, clave);
  }

  editarNumeroAlterno(
    id: string,
    c: CambioDeNumeroAlterno,
    clave: string,
  ): Promise<ResultadoApi<NumeroAlterno>> {
    return this.editar('numeros-alternos', id, c, clave);
  }

  // ---- versiones del catálogo (aut.catalogo.importar) ----

  listarVersiones(
    c: Paginacion & { estado?: string | null },
  ): Promise<ResultadoApi<Pagina<VersionDeCatalogo>>> {
    return this.lista('versiones', c, { estado: c.estado });
  }

  obtenerVersion(id: string, c: Paginacion): Promise<ResultadoApi<VersionDeCatalogo>> {
    return this.llamar(
      this.http.get<VersionDeCatalogo>(`${this.base}/versiones/${seg(id)}`, {
        params: parametros(c),
      }),
    );
  }

  /** Cargar una versión ya es la simulación: no cambia nada visible hasta activarla. Multiparte: `archivo` y `numero`. */
  cargarVersion(
    archivo: File,
    numero: number,
    clave: string,
  ): Promise<ResultadoApi<VersionDeCatalogo>> {
    const datos = new FormData();
    datos.append('archivo', archivo, archivo.name);
    datos.append('numero', String(numero));
    return this.crear('versiones', datos, clave);
  }

  activarVersion(
    id: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<VersionDeCatalogo>> {
    return this.accion('versiones', id, 'activar', { version }, clave);
  }

  descartarVersion(
    id: string,
    c: { motivo: string; version: number },
    clave: string,
  ): Promise<ResultadoApi<VersionDeCatalogo>> {
    return this.accion('versiones', id, 'descartar', c, clave);
  }

  // ---- vehículo de la unidad (ter.unidad.administrar) ----

  obtenerVehiculoDeUnidad(unidadId: string): Promise<ResultadoApi<VehiculoDeUnidad>> {
    return this.llamar(
      this.http.get<VehiculoDeUnidad>(`${this.base}/unidades/${seg(unidadId)}/vehiculo`),
    );
  }

  /** Sin `version` (o con 0) crea y responde 201; con `version` actualiza. Todos los campos son opcionales. */
  guardarVehiculoDeUnidad(
    unidadId: string,
    d: DatosDeVehiculoDeUnidad,
    clave: string,
  ): Promise<ResultadoApi<VehiculoDeUnidad>> {
    return this.llamar(
      this.http.put<VehiculoDeUnidad>(
        `${this.base}/unidades/${seg(unidadId)}/vehiculo`,
        d,
        conClave(clave),
      ),
    );
  }
}
