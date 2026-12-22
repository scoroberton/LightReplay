FROM node:22-alpine
COPY release.cjs /release.cjs
WORKDIR /out
ENTRYPOINT ["node","/release.cjs"]
