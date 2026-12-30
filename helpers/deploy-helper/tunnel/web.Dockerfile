# Static server for the Quick Tunnel. The official Alpine image and Alpine's
# main-repository nginx and ngx_brotli packages are maintained together with
# each Alpine release, so brotli_static needs no third-party image.
FROM alpine:3.23
RUN apk add --no-cache nginx nginx-mod-http-brotli \
    && ln -sf /dev/stdout /var/log/nginx/access.log \
    && ln -sf /dev/stderr /var/log/nginx/error.log \
    && rm -f /etc/nginx/http.d/default.conf
EXPOSE 80
STOPSIGNAL SIGQUIT
CMD ["nginx", "-g", "daemon off;"]
