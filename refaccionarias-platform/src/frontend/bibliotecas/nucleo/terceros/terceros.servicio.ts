import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ENTORNO } from '../configuracion/entorno';
import { Paginacion, ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { MENSAJES_TER } from './terceros.mensajes';
import type {
  CambioDeClasificacionDeTercero,
  CambioDePropietarioHecho,
  CambioDeCondiciones,
  CambioDeTercero,
  CambioDeTipoDeUnidad,
  CambioDeUnidad,
  ClasificacionDeTercero,
  Coincidencia,
  Condiciones,
  ConsultaDeDuplicados,
  DatosDeCambioDePropietario,
  DatosDeClasificacionDeTercero,
  DatosDeTipoDeUnidad,
  ConsultaDeTerceros,
  ConsultaDeUnidades,
  Contacto,
  DatosDeContacto,
  DatosDeDireccion,
  DatosDeTerceroNuevo,
  DatosDeUnidadNueva,
  Direccion,
  EnvioDeImportacion,
  Historial,
  ImportacionDeTerceros,
  RolDeTercero,
  Tercero,
  TipoDeUnidad,
  Unidad,
  PropietarioDeUnidad,
} from './terceros.tipos';

type Recurso = 'contactos' | 'direcciones';

/** Un segmento de la ruta: se codifica para que un id raro no cambie la ruta. */
const seg = encodeURIComponent;

/**
 * Cliente de la API de TER (IT-024; SPEC-TER-001 §5.1). Cada método hace una sola petición con el
 * contrato exacto: rutas y cuerpos de §5.1, `PUT` con `version`, acciones con `version` en el cuerpo y el
 * `DELETE` lógico con `?version=`. Empresa y sucursal salen de la sesión y nunca se mandan. Toda
 * escritura lleva `Idempotency-Key` (la clave la da quien llama: un intento lógico, `IntentoLogico`);
 * `buscar-duplicados` es una consulta y no la lleva. No hay `DELETE` de tercero ni de unidad (BR-TER-002).
 */
@Injectable({ providedIn: 'root' })
export class TercerosServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/ter`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_TER);
  }

  // ---- terceros ----

  listarTerceros(c: ConsultaDeTerceros): Promise<ResultadoApi<Pagina<Tercero>>> {
    const params = parametros(c, {
      q: c.q,
      rol: c.rol,
      estado: c.estado,
      clasificacionId: c.clasificacionId,
      incompleto: c.incompleto,
      bloqueado: c.bloqueado,
    });
    return this.llamar(this.http.get<Pagina<Tercero>>(`${this.base}/terceros`, { params }));
  }

  obtenerTercero(id: string): Promise<ResultadoApi<Tercero>> {
    return this.llamar(this.http.get<Tercero>(`${this.base}/terceros/${seg(id)}`));
  }

  crearTercero(datos: DatosDeTerceroNuevo, clave: string): Promise<ResultadoApi<Tercero>> {
    return this.llamar(this.http.post<Tercero>(`${this.base}/terceros`, datos, conClave(clave)));
  }

  editarTercero(
    id: string,
    cambio: CambioDeTercero,
    clave: string,
  ): Promise<ResultadoApi<Tercero>> {
    return this.llamar(
      this.http.put<Tercero>(`${this.base}/terceros/${seg(id)}`, cambio, conClave(clave)),
    );
  }

  agregarRol(
    id: string,
    rol: RolDeTercero,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Tercero>> {
    return this.llamar(
      this.http.post<Tercero>(
        `${this.base}/terceros/${seg(id)}/roles`,
        { rol, version },
        conClave(clave),
      ),
    );
  }

  /** Quitar un rol (DEC-116, decisión 15): `DELETE /{id}/roles/{rol}?version=`. */
  quitarRol(
    id: string,
    rol: RolDeTercero,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Tercero>> {
    return this.llamar(
      this.http.delete<Tercero>(`${this.base}/terceros/${seg(id)}/roles/${seg(rol)}`, {
        params: { version },
        ...conClave(clave),
      }),
    );
  }

  inactivar(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Tercero>> {
    return this.llamar(
      this.http.post<Tercero>(
        `${this.base}/terceros/${seg(id)}/inactivar`,
        { motivo, version },
        conClave(clave),
      ),
    );
  }

  /** Reactivar un tercero (DEC-116, decisión 15): `POST /{id}/reactivar`. */
  reactivar(id: string, version: number, clave: string): Promise<ResultadoApi<Tercero>> {
    return this.llamar(
      this.http.post<Tercero>(
        `${this.base}/terceros/${seg(id)}/reactivar`,
        { version },
        conClave(clave),
      ),
    );
  }

  /** Los valores son los finales: `false` desbloquea. */
  bloquear(
    id: string,
    cuerpo: {
      bloqueadoVentas: boolean;
      bloqueadoCompras: boolean;
      motivo: string;
      version: number;
    },
    clave: string,
  ): Promise<ResultadoApi<Tercero>> {
    return this.llamar(
      this.http.post<Tercero>(`${this.base}/terceros/${seg(id)}/bloquear`, cuerpo, conClave(clave)),
    );
  }

  listarClasificaciones(
    p: Paginacion = { pagina: 1, tamano: 200 },
  ): Promise<ResultadoApi<Pagina<ClasificacionDeTercero>>> {
    return this.llamar(
      this.http.get<Pagina<ClasificacionDeTercero>>(`${this.base}/clasificaciones`, {
        params: parametros(p),
      }),
    );
  }

  /** `POST /ter/clasificaciones` (`ter.tercero.editar`): clave y nombre. */
  crearClasificacion(
    d: DatosDeClasificacionDeTercero,
    clave: string,
  ): Promise<ResultadoApi<ClasificacionDeTercero>> {
    return this.llamar(
      this.http.post<ClasificacionDeTercero>(`${this.base}/clasificaciones`, d, conClave(clave)),
    );
  }

  /** `PUT /ter/clasificaciones/{id}`: nombre, `activo` y `version`. Nunca se borra (se desactiva). */
  editarClasificacion(
    id: string,
    c: CambioDeClasificacionDeTercero,
    clave: string,
  ): Promise<ResultadoApi<ClasificacionDeTercero>> {
    return this.llamar(
      this.http.put<ClasificacionDeTercero>(
        `${this.base}/clasificaciones/${seg(id)}`,
        c,
        conClave(clave),
      ),
    );
  }

  // ---- duplicados ----

  buscarDuplicados(
    c: ConsultaDeDuplicados,
  ): Promise<ResultadoApi<{ coincidencias: Coincidencia[] }>> {
    return this.llamar(
      this.http.post<{ coincidencias: Coincidencia[] }>(
        `${this.base}/terceros/buscar-duplicados`,
        c,
      ),
    );
  }

  // ---- contactos y direcciones ----

  listarContactos(id: string, activo?: boolean): Promise<ResultadoApi<Pagina<Contacto>>> {
    return this.listar<Contacto>(id, 'contactos', activo);
  }
  crearContacto(id: string, d: DatosDeContacto, clave: string): Promise<ResultadoApi<Contacto>> {
    return this.crear<Contacto>(id, 'contactos', d, clave);
  }
  editarContacto(
    id: string,
    contactoId: string,
    d: Partial<DatosDeContacto> & { version: number },
    clave: string,
  ): Promise<ResultadoApi<Contacto>> {
    return this.editar<Contacto>(id, 'contactos', contactoId, d, clave);
  }
  borrarContacto(
    id: string,
    contactoId: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<void>> {
    return this.borrar(id, 'contactos', contactoId, version, clave);
  }

  listarDirecciones(id: string, activo?: boolean): Promise<ResultadoApi<Pagina<Direccion>>> {
    return this.listar<Direccion>(id, 'direcciones', activo);
  }
  crearDireccion(id: string, d: DatosDeDireccion, clave: string): Promise<ResultadoApi<Direccion>> {
    return this.crear<Direccion>(id, 'direcciones', d, clave);
  }
  editarDireccion(
    id: string,
    direccionId: string,
    d: Partial<DatosDeDireccion> & { version: number },
    clave: string,
  ): Promise<ResultadoApi<Direccion>> {
    return this.editar<Direccion>(id, 'direcciones', direccionId, d, clave);
  }
  borrarDireccion(
    id: string,
    direccionId: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<void>> {
    return this.borrar(id, 'direcciones', direccionId, version, clave);
  }

  private listar<T>(id: string, r: Recurso, activo?: boolean): Promise<ResultadoApi<Pagina<T>>> {
    const params = parametros({ pagina: 1, tamano: 200 }, { activo });
    return this.llamar(
      this.http.get<Pagina<T>>(`${this.base}/terceros/${seg(id)}/${r}`, { params }),
    );
  }
  private crear<T>(id: string, r: Recurso, d: object, clave: string): Promise<ResultadoApi<T>> {
    return this.llamar(
      this.http.post<T>(`${this.base}/terceros/${seg(id)}/${r}`, d, conClave(clave)),
    );
  }
  private editar<T>(
    id: string,
    r: Recurso,
    hijo: string,
    d: object,
    clave: string,
  ): Promise<ResultadoApi<T>> {
    return this.llamar(
      this.http.put<T>(`${this.base}/terceros/${seg(id)}/${r}/${seg(hijo)}`, d, conClave(clave)),
    );
  }
  private borrar(
    id: string,
    r: Recurso,
    hijo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<void>> {
    return this.llamar(
      this.http.delete<void>(`${this.base}/terceros/${seg(id)}/${r}/${seg(hijo)}`, {
        params: { version },
        ...conClave(clave),
      }),
    );
  }

  // ---- condiciones ----

  obtenerCondiciones(id: string): Promise<ResultadoApi<Condiciones>> {
    return this.llamar(this.http.get<Condiciones>(`${this.base}/terceros/${seg(id)}/condiciones`));
  }

  editarCondiciones(
    id: string,
    cambio: CambioDeCondiciones,
    clave: string,
  ): Promise<ResultadoApi<Condiciones>> {
    return this.llamar(
      this.http.put<Condiciones>(
        `${this.base}/terceros/${seg(id)}/condiciones`,
        cambio,
        conClave(clave),
      ),
    );
  }

  // ---- vista única ----

  obtenerHistorial(
    id: string,
    p: Paginacion & { modulo?: string; desde?: string; hasta?: string },
  ): Promise<ResultadoApi<Historial>> {
    const params = parametros(p, { modulo: p.modulo, desde: p.desde, hasta: p.hasta });
    return this.llamar(
      this.http.get<Historial>(`${this.base}/terceros/${seg(id)}/historial`, { params }),
    );
  }

  // ---- unidades ----

  listarUnidades(c: ConsultaDeUnidades): Promise<ResultadoApi<Pagina<Unidad>>> {
    const params = parametros(c, {
      q: c.q,
      identificador: c.identificador,
      clienteId: c.clienteId,
      tipoUnidadId: c.tipoUnidadId,
      estado: c.estado,
    });
    return this.llamar(this.http.get<Pagina<Unidad>>(`${this.base}/unidades`, { params }));
  }

  obtenerUnidad(id: string): Promise<ResultadoApi<Unidad>> {
    return this.llamar(this.http.get<Unidad>(`${this.base}/unidades/${seg(id)}`));
  }

  crearUnidad(d: DatosDeUnidadNueva, clave: string): Promise<ResultadoApi<Unidad>> {
    return this.llamar(this.http.post<Unidad>(`${this.base}/unidades`, d, conClave(clave)));
  }

  editarUnidad(id: string, c: CambioDeUnidad, clave: string): Promise<ResultadoApi<Unidad>> {
    return this.llamar(
      this.http.put<Unidad>(`${this.base}/unidades/${seg(id)}`, c, conClave(clave)),
    );
  }

  cambiarPropietario(
    id: string,
    d: DatosDeCambioDePropietario,
    clave: string,
  ): Promise<ResultadoApi<CambioDePropietarioHecho>> {
    return this.llamar(
      this.http.post<CambioDePropietarioHecho>(
        `${this.base}/unidades/${seg(id)}/cambiar-propietario`,
        d,
        conClave(clave),
      ),
    );
  }

  listarPropietarios(id: string): Promise<ResultadoApi<readonly PropietarioDeUnidad[]>> {
    return this.llamar(
      this.http.get<readonly PropietarioDeUnidad[]>(
        `${this.base}/unidades/${seg(id)}/propietarios`,
      ),
    );
  }

  listarTiposDeUnidad(
    p: Paginacion = { pagina: 1, tamano: 200 },
  ): Promise<ResultadoApi<Pagina<TipoDeUnidad>>> {
    return this.llamar(
      this.http.get<Pagina<TipoDeUnidad>>(`${this.base}/tipos-unidad`, {
        params: parametros(p),
      }),
    );
  }

  /** `POST /ter/tipos-unidad` (`ter.unidad.administrar`): clave, nombre y medida de uso. */
  crearTipoDeUnidad(d: DatosDeTipoDeUnidad, clave: string): Promise<ResultadoApi<TipoDeUnidad>> {
    return this.llamar(
      this.http.post<TipoDeUnidad>(`${this.base}/tipos-unidad`, d, conClave(clave)),
    );
  }

  /** `PUT /ter/tipos-unidad/{id}`: nombre, medida, `activo` y `version`. */
  editarTipoDeUnidad(
    id: string,
    c: CambioDeTipoDeUnidad,
    clave: string,
  ): Promise<ResultadoApi<TipoDeUnidad>> {
    return this.llamar(
      this.http.put<TipoDeUnidad>(`${this.base}/tipos-unidad/${seg(id)}`, c, conClave(clave)),
    );
  }

  // ---- importación de clientes y proveedores (IT-203; SPEC-TER-001 §14.2) ----

  /** `POST /ter/importaciones`, multiparte: `archivo`, `simular` y, si vienen, `huella` e `id`. */
  importarTerceros(
    e: EnvioDeImportacion,
    clave: string,
  ): Promise<ResultadoApi<ImportacionDeTerceros>> {
    const datos = new FormData();
    datos.append('archivo', e.archivo, e.archivo.name);
    datos.append('simular', String(e.simular));
    if (e.huella) datos.append('huella', e.huella);
    if (e.id) datos.append('id', e.id);
    return this.llamar(
      this.http.post<ImportacionDeTerceros>(`${this.base}/importaciones`, datos, conClave(clave)),
    );
  }

  /** `GET /ter/importaciones/plantilla`: CSV en UTF-8 con BOM, solo con los encabezados. */
  descargarPlantillaDeImportacion(): Promise<ResultadoApi<Blob>> {
    return this.llamar(
      this.http.get(`${this.base}/importaciones/plantilla`, { responseType: 'blob' }),
    );
  }

  listarImportaciones(p: Paginacion): Promise<ResultadoApi<Pagina<ImportacionDeTerceros>>> {
    return this.llamar(
      this.http.get<Pagina<ImportacionDeTerceros>>(`${this.base}/importaciones`, {
        params: parametros(p),
      }),
    );
  }

  /** `pagina` y `tamano` aplican a las listas de errores y advertencias. */
  obtenerImportacion(id: string, p: Paginacion): Promise<ResultadoApi<ImportacionDeTerceros>> {
    return this.llamar(
      this.http.get<ImportacionDeTerceros>(`${this.base}/importaciones/${seg(id)}`, {
        params: parametros(p),
      }),
    );
  }
}
