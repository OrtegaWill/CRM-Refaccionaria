import { HttpContextToken } from '@angular/common/http';

/**
 * Marca la petición que lleva las credenciales de OTRA persona (el autorizador de IT-020, SPEC-CORE-002
 * §6.1). Un 401 de esa petición es «credenciales no válidas»: el interceptor de sesión no renueva ni
 * vence la sesión del solicitante por él.
 */
export const CREDENCIALES_DE_TERCERO = new HttpContextToken<boolean>(() => false);
