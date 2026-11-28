FROM docker.io/archlinux/archlinux:base

COPY setup.sh /setup.sh
RUN bash /setup.sh

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
