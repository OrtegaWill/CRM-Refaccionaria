import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { ResultadoApi, llamarApi } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_CORE } from './core.mensajes';
import { ErrorUi, errorUi } from './administracion.errores';
import type {
  Acceso,
  AccionDeSucursal,
  AccionDeUsuario,
  Asignacion,
  ComprobacionDeLicencia,
  ContrasenaTemporal,
  DatosDeEmpresa,
  DatosDeRol,
  DatosDeUsuarioNuevo,
  Empresa,
  EstadoUsuario,
  LicenciaDeSucursal,
  Organizacion,
  Pagina,
  PermisoDelCatalogo,
  Rol,
  RolDetalle,
  Sucursal,
  TipoAlcance,
  Usuario,
  UsuarioCreado,
} from './administracion.tipos';

/** Resultado de una llamada: el valor, o el error ya traducido para mostrarlo. Nunca lanza. */
export type Resultado<T> =
  { readonly ok: true; readonly valor: T } | { readonly ok: false; readonly error: ErrorUi };

export interface ConsultaDeLista {
  readonly pagina: number;
  readonly tamano: number;
}

export interface ConsultaDeUsuarios extends ConsultaDeLista {
  readonly estado?: EstadoUsuario | null;
}

/**
 * Cliente de la API de administración de CORE (IT-016; catalogo-api §2). Cada método hace una sola
 * petición con el contrato exacto del servidor: las rutas son las de `Core.Api/Rutas*.cs`, `PUT`
 * lleva siempre `version`, las listas pagan `?pagina=&tamano=` y responden `datos`. Empresa y
 * sucursal salen de la sesión del servidor y nunca se mandan. No guarda nada: lo que devuelve, incluida
 * la contraseña temporal, solo existe en el valor de retorno de quien lo pidió.
 *
 * La idempotencia (`Idempotency-Key`) llega con SPEC-CORE-002 (notas de IT-011) y todavía no se manda.
 */
@Injectable({ providedIn: 'root' })
export class AdministracionServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/core`;
  }

  private async llamar<T>(peticion: Observable<T>): Promise<Resultado<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: errorUi(e) };
    }
  }

  private paginar(consulta: ConsultaDeLista): HttpParams {
    return new HttpParams().set('pagina', consulta.pagina).set('tamano', consulta.tamano);
  }

  // ---- usuarios ----

  listarUsuarios(consulta: ConsultaDeUsuarios): Promise<Resultado<Pagina<Usuario>>> {
    let params = this.paginar(consulta);
    if (consulta.estado) params = params.set('estado', consulta.estado);
    return this.llamar(this.http.get<Pagina<Usuario>>(`${this.base}/usuarios`, { params }));
  }

  obtenerUsuario(id: string): Promise<Resultado<Usuario>> {
    return this.llamar(this.http.get<Usuario>(`${this.base}/usuarios/${id}`));
  }

  /** Historial de accesos (FR-CORE-006): solo lectura, del más reciente al más antiguo. */
  listarAccesos(usuarioId: string, consulta: ConsultaDeLista): Promise<Resultado<Pagina<Acceso>>> {
    const params = this.paginar(consulta);
    return this.llamar(
      this.http.get<Pagina<Acceso>>(`${this.base}/usuarios/${usuarioId}/accesos`, { params }),
    );
  }

  crearUsuario(datos: DatosDeUsuarioNuevo): Promise<Resultado<UsuarioCreado>> {
    return this.llamar(this.http.post<UsuarioCreado>(`${this.base}/usuarios`, datos));
  }

  editarUsuario(id: string, nombre: string, version: number): Promise<Resultado<Usuario>> {
    return this.llamar(this.http.put<Usuario>(`${this.base}/usuarios/${id}`, { nombre, version }));
  }

  cambiarEstadoDeUsuario(id: string, accion: AccionDeUsuario): Promise<Resultado<Usuario>> {
    return this.llamar(this.http.post<Usuario>(`${this.base}/usuarios/${id}/${accion}`, null));
  }

  restablecerContrasena(id: string): Promise<Resultado<ContrasenaTemporal>> {
    return this.llamar(
      this.http.post<ContrasenaTemporal>(
        `${this.base}/usuarios/${id}/restablecer-contrasena`,
        null,
      ),
    );
  }

  listarAsignaciones(usuarioId: string): Promise<Resultado<readonly Asignacion[]>> {
    return this.llamar(
      this.http.get<readonly Asignacion[]>(`${this.base}/usuarios/${usuarioId}/asignaciones`),
    );
  }

  asignar(
    usuarioId: string,
    asignacion: { rolId: string; tipoAlcance: TipoAlcance; alcanceId: string },
  ): Promise<Resultado<Asignacion>> {
    return this.llamar(
      this.http.post<Asignacion>(`${this.base}/usuarios/${usuarioId}/asignaciones`, asignacion),
    );
  }

  quitarAsignacion(usuarioId: string, asignacionId: string): Promise<Resultado<void>> {
    return this.llamar(
      this.http.delete<void>(`${this.base}/usuarios/${usuarioId}/asignaciones/${asignacionId}`),
    );
  }

  // ---- roles ----

  listarRoles(consulta: ConsultaDeLista): Promise<Resultado<Pagina<Rol>>> {
    return this.llamar(
      this.http.get<Pagina<Rol>>(`${this.base}/roles`, { params: this.paginar(consulta) }),
    );
  }

  obtenerRol(id: string): Promise<Resultado<RolDetalle>> {
    return this.llamar(this.http.get<RolDetalle>(`${this.base}/roles/${id}`));
  }

  crearRol(datos: DatosDeRol): Promise<Resultado<RolDetalle>> {
    return this.llamar(this.http.post<RolDetalle>(`${this.base}/roles`, datos));
  }

  editarRol(id: string, datos: DatosDeRol, version: number): Promise<Resultado<RolDetalle>> {
    return this.llamar(
      this.http.put<RolDetalle>(`${this.base}/roles/${id}`, { ...datos, version }),
    );
  }

  copiarRol(id: string, nombre: string): Promise<Resultado<RolDetalle>> {
    return this.llamar(this.http.post<RolDetalle>(`${this.base}/roles/${id}/copiar`, { nombre }));
  }

  listarPermisos(): Promise<Resultado<readonly PermisoDelCatalogo[]>> {
    return this.llamar(this.http.get<readonly PermisoDelCatalogo[]>(`${this.base}/permisos`));
  }

  // ---- sucursales, empresa y organización ----

  listarSucursales(consulta: ConsultaDeLista): Promise<Resultado<Pagina<Sucursal>>> {
    return this.llamar(
      this.http.get<Pagina<Sucursal>>(`${this.base}/sucursales`, {
        params: this.paginar(consulta),
      }),
    );
  }

  /** `zonaHoraria` solo viaja si se eligió una; sin ella la sucursal hereda la de la empresa (IT-476). */
  crearSucursal(
    codigo: string,
    nombre: string,
    zonaHoraria: string | null = null,
  ): Promise<Resultado<Sucursal>> {
    const cuerpo = zonaHoraria ? { codigo, nombre, zonaHoraria } : { codigo, nombre };
    return this.llamar(this.http.post<Sucursal>(`${this.base}/sucursales`, cuerpo));
  }

  /**
   * El código de una sucursal no se edita. `zonaHoraria` siempre viaja: `null` quita la propia y la sucursal vuelve a
   * heredar la de la empresa (IT-476, D2).
   */
  editarSucursal(
    id: string,
    nombre: string,
    version: number,
    zonaHoraria: string | null,
  ): Promise<Resultado<Sucursal>> {
    return this.llamar(
      this.http.put<Sucursal>(`${this.base}/sucursales/${id}`, { nombre, zonaHoraria, version }),
    );
  }

  cambiarEstadoDeSucursal(id: string, accion: AccionDeSucursal): Promise<Resultado<Sucursal>> {
    return this.llamar(this.http.post<Sucursal>(`${this.base}/sucursales/${id}/${accion}`, null));
  }

  /** `GET /core/empresas` responde solo la empresa de la sesión, en una página de un elemento. */
  async obtenerEmpresaPropia(): Promise<Resultado<Empresa | null>> {
    const r = await this.llamar(this.http.get<Pagina<Empresa>>(`${this.base}/empresas`));
    return r.ok ? { ok: true, valor: r.valor.datos[0] ?? null } : r;
  }

  editarEmpresa(id: string, datos: DatosDeEmpresa, version: number): Promise<Resultado<Empresa>> {
    return this.llamar(
      this.http.put<Empresa>(`${this.base}/empresas/${id}`, { ...datos, version }),
    );
  }

  obtenerOrganizacion(): Promise<Resultado<Organizacion>> {
    return this.llamar(this.http.get<Organizacion>(`${this.base}/organizacion`));
  }

  // ---- licencia (SPEC-SYN-004 §8; IT-630) ----

  obtenerLicencia(): Promise<ResultadoApi<LicenciaDeSucursal>> {
    return llamarApi(this.http.get<LicenciaDeSucursal>(`${this.base}/licencia`), MENSAJES_CORE);
  }

  /** El cuerpo es el archivo tal cual. Sin clave de idempotencia: repetir el mismo archivo no cambia nada (IT-599, D5). */
  comprobarLicencia(archivo: string): Promise<ResultadoApi<ComprobacionDeLicencia>> {
    return llamarApi(
      this.http.post<ComprobacionDeLicencia>(`${this.base}/licencia/comprobar`, archivo),
      MENSAJES_CORE,
    );
  }

  instalarLicencia(archivo: string): Promise<ResultadoApi<LicenciaDeSucursal>> {
    return llamarApi(
      this.http.post<LicenciaDeSucursal>(`${this.base}/licencia`, archivo),
      MENSAJES_CORE,
    );
  }
}
