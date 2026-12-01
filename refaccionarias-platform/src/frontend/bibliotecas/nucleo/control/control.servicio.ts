import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Resultado } from '../administracion/administracion.servicio';
import type { Pagina } from '../administracion/administracion.tipos';
import { ENTORNO } from '../configuracion/entorno';
import { CABECERA_IDEMPOTENCIA } from '../idempotencia/idempotencia';
import { llamar } from './llamar';
import type {
  CambioDeElementoDeCatalogo,
  CambioDeSerie,
  ConsultaDeBitacora,
  CuerpoDeParametro,
  DatosDeElementoDeCatalogo,
  DatosDeSerieNueva,
  ElementoDeCatalogo,
  EstadoDeRespaldo,
  ModuloDeCore,
  NombreDeCatalogo,
  Parametro,
  RegistroDeBitacora,
  SerieDeFolio,
} from './control.tipos';

interface Paginacion {
  readonly pagina: number;
  readonly tamano: number;
}

const cabeceras = (clave: string) => ({ [CABECERA_IDEMPOTENCIA]: clave });

/**
 * Cliente de bitácora, parámetros, catálogos, series, módulos y respaldo de CORE (IT-020; SPEC-CORE-002
 * §5.1). Cada método hace una sola petición con el contrato exacto: las rutas y los cuerpos son los de
 * §5.1, `PUT` lleva `version`, las listas pagan `?pagina=&tamano=` y responden `datos`, y empresa y
 * sucursal salen de la sesión del servidor (nunca se mandan). Las escrituras llevan `Idempotency-Key`.
 * La bitácora es de solo lectura: este servicio no tiene ningún método de cambio ni de borrado para ella.
 */
@Injectable({ providedIn: 'root' })
export class ControlServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/core`;
  }

  private paginar(p: Paginacion): HttpParams {
    return new HttpParams().set('pagina', p.pagina).set('tamano', p.tamano);
  }

  // ---- bitácora (solo lectura) ----

  consultarBitacora(c: ConsultaDeBitacora): Promise<Resultado<Pagina<RegistroDeBitacora>>> {
    let params = this.paginar(c).set('desde', c.desde).set('hasta', c.hasta);
    if (c.usuarioId) params = params.set('usuarioId', c.usuarioId);
    if (c.entidad) params = params.set('entidad', c.entidad);
    if (c.entidadId) params = params.set('entidadId', c.entidadId);
    if (c.accion) params = params.set('accion', c.accion);
    return llamar(this.http.get<Pagina<RegistroDeBitacora>>(`${this.base}/bitacora`, { params }));
  }

  // ---- parámetros ----

  listarParametros(p: Paginacion & { modulo?: string }): Promise<Resultado<Pagina<Parametro>>> {
    let params = this.paginar(p);
    if (p.modulo) params = params.set('modulo', p.modulo);
    return llamar(this.http.get<Pagina<Parametro>>(`${this.base}/parametros`, { params }));
  }

  editarParametro(
    codigo: string,
    cuerpo: CuerpoDeParametro,
    clave: string,
  ): Promise<Resultado<Parametro>> {
    return llamar(
      this.http.put<Parametro>(`${this.base}/parametros/${encodeURIComponent(codigo)}`, cuerpo, {
        headers: cabeceras(clave),
      }),
    );
  }

  // ---- catálogos generales ----

  listarCatalogo(
    nombre: NombreDeCatalogo,
    p: Paginacion & { activo?: boolean | null },
  ): Promise<Resultado<Pagina<ElementoDeCatalogo>>> {
    let params = this.paginar(p);
    if (p.activo !== undefined && p.activo !== null) params = params.set('activo', p.activo);
    return llamar(
      this.http.get<Pagina<ElementoDeCatalogo>>(
        `${this.base}/catalogos/${encodeURIComponent(nombre)}`,
        { params },
      ),
    );
  }

  crearElementoDeCatalogo(
    nombre: NombreDeCatalogo,
    datos: DatosDeElementoDeCatalogo,
    clave: string,
  ): Promise<Resultado<ElementoDeCatalogo>> {
    return llamar(
      this.http.post<ElementoDeCatalogo>(
        `${this.base}/catalogos/${encodeURIComponent(nombre)}`,
        datos,
        {
          headers: cabeceras(clave),
        },
      ),
    );
  }

  editarElementoDeCatalogo(
    nombre: NombreDeCatalogo,
    id: string,
    cambio: CambioDeElementoDeCatalogo,
    clave: string,
  ): Promise<Resultado<ElementoDeCatalogo>> {
    return llamar(
      this.http.put<ElementoDeCatalogo>(
        `${this.base}/catalogos/${encodeURIComponent(nombre)}/${encodeURIComponent(id)}`,
        cambio,
        {
          headers: cabeceras(clave),
        },
      ),
    );
  }

  // ---- series de folios ----

  listarSeries(
    p: Paginacion & { tipoDocumento?: string },
  ): Promise<Resultado<Pagina<SerieDeFolio>>> {
    let params = this.paginar(p);
    if (p.tipoDocumento) params = params.set('tipoDocumento', p.tipoDocumento);
    return llamar(this.http.get<Pagina<SerieDeFolio>>(`${this.base}/series`, { params }));
  }

  crearSerie(datos: DatosDeSerieNueva, clave: string): Promise<Resultado<SerieDeFolio>> {
    return llamar(
      this.http.post<SerieDeFolio>(`${this.base}/series`, datos, { headers: cabeceras(clave) }),
    );
  }

  editarSerie(id: string, cambio: CambioDeSerie, clave: string): Promise<Resultado<SerieDeFolio>> {
    return llamar(
      this.http.put<SerieDeFolio>(`${this.base}/series/${encodeURIComponent(id)}`, cambio, {
        headers: cabeceras(clave),
      }),
    );
  }

  // ---- módulos ----

  listarModulos(): Promise<Resultado<readonly ModuloDeCore[]>> {
    return llamar(this.http.get<readonly ModuloDeCore[]>(`${this.base}/modulos`));
  }

  cambiarModulo(
    codigo: string,
    accion: 'habilitar' | 'deshabilitar',
    clave: string,
  ): Promise<Resultado<ModuloDeCore>> {
    return llamar(
      this.http.post<ModuloDeCore>(
        `${this.base}/modulos/${encodeURIComponent(codigo)}/${accion}`,
        null,
        {
          headers: cabeceras(clave),
        },
      ),
    );
  }

  // ---- respaldo ----

  consultarRespaldo(): Promise<Resultado<EstadoDeRespaldo>> {
    return llamar(this.http.get<EstadoDeRespaldo>(`${this.base}/respaldos/estado`));
  }
}
