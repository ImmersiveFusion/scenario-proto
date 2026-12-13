# The toolchain, pinned by digest. Renovate's dockerfile manager keeps every
# FROM line current (as in opentelemetry-proto). The Makefile reads the
# markdownlint, lychee and node images from the "AS" names below, and builds
# the "toolchain" stage for buf, protoc, protoc-gen-go and Go (tools/checks).
FROM davidanson/markdownlint-cli2:v0.24.2@sha256:c768e94d8bb161c449bde28f60656929ca1f02c3010a405f65c9cac71563a889 AS markdownlint
FROM lycheeverse/lychee:0.24.2@sha256:e2d19e57cf6ab037026f20b8e449a1f30d9d7f81eef4194763aab2eab20bd28d AS lychee
FROM node:24.24.0-alpine@sha256:0b019592717d952c939500c73f855a8441f7b6d0b9ad4b4cdcaf086c7de477c4 AS node
FROM bufbuild/buf:1.76.0@sha256:d81ef436d89faaffda2f5241ebccc9e4a5a9c3aed626a2dab1a54086b01487ed AS bufbuild

FROM golang:1.27.5-bookworm@sha256:d4287285014a0f2664e06158c254c19ac707abbdc2120e66cf6a5b6b6d29ed8f AS toolchain
# protoc, for buf's protoc_builtin C# generator. The checksum is the release
# asset digest GitHub publishes for this file; bump both together.
ADD --checksum=sha256:afa8f4004b4c8f446c03359258f6819d57bf061e6a92d5d52b42949a28c6ba88 \
    https://github.com/protocolbuffers/protobuf/releases/download/v37.0/protoc-37.0-linux-x86_64.zip /tmp/protoc.zip
RUN apt-get update \
 && apt-get install -y --no-install-recommends unzip \
 && unzip -q /tmp/protoc.zip -d /usr/local \
 && rm -f /tmp/protoc.zip /usr/local/readme.txt \
 && apt-get clean
# protoc-gen-go, at the google.golang.org/protobuf version tools/checks uses.
RUN GOBIN=/usr/local/bin GOTOOLCHAIN=local go install google.golang.org/protobuf/cmd/protoc-gen-go@v1.36.12
COPY --from=bufbuild /usr/local/bin/buf /usr/local/bin/buf
ENV GOTOOLCHAIN=local
