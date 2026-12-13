# scenario-proto Makefile.
#
# Mirrors opentelemetry-proto's targets, with departure D16 (docs/requirements.md):
# `buf generate` with local plugins in the digest-pinned toolchain image
# replaces the per-file docker protoc calls, only Go and C# are generated,
# and lint, conformance and regen are added. Every tool runs in a container
# whose image is pinned by digest in dependencies.Dockerfile.

SHELL := /bin/bash
.SHELLFLAGS := -euo pipefail -c

DEPENDENCIES_DOCKERFILE := ./dependencies.Dockerfile
MARKDOWNLINT_IMAGE ?= $(shell awk '$$4=="markdownlint" {print $$2}' $(DEPENDENCIES_DOCKERFILE))
LYCHEE_IMAGE ?= $(shell awk '$$4=="lychee" {print $$2}' $(DEPENDENCIES_DOCKERFILE))
NODE_IMAGE ?= $(shell awk '$$4=="node" {print $$2}' $(DEPENDENCIES_DOCKERFILE))
TOOLCHAIN_IMAGE ?= scenario-proto-toolchain:local

GENDIR := gen
PROTO_GEN_GO_DIR := $(GENDIR)/go
PROTO_GEN_CSHARP_DIR := $(GENDIR)/csharp
DESCRIPTORS := $(GENDIR)/descriptors.binpb

# The toolchain runs as the calling user, with its caches in /tmp, and may
# read the repo's git metadata (buf breaking, the submodule check).
DOCKER_RUN := docker run --rm -u "$$(id -u):$$(id -g)" \
	-e HOME=/tmp -e GOPATH=/tmp/go -e GOCACHE=/tmp/go-cache -e GOMODCACHE=/tmp/go-mod -e GOTOOLCHAIN=local \
	-e GIT_CONFIG_COUNT=1 -e GIT_CONFIG_KEY_0=safe.directory -e GIT_CONFIG_VALUE_0='*' \
	-v "$(CURDIR):/workspace" -w /workspace $(TOOLCHAIN_IMAGE)
BUF := $(DOCKER_RUN) buf
# tools/checks is its own Go module; paths below are relative to it.
GO_CHECKS := $(DOCKER_RUN) go -C tools/checks run ./cmd/checks
GO_VECTORGEN := $(DOCKER_RUN) go -C tools/checks run ./cmd/vectorgen -out ../../conformance/vectors

# breaking-change runs against the last strict x.y.z release tag (D9: no
# "v" prefix on this repo's tags). With no tag yet, it is skipped, and the
# parity check covers the gap.
LAST_RELEASE_TAG := $(shell git tag --list --sort=-v:refname 2>/dev/null | grep -E '^[0-9]+\.[0-9]+\.[0-9]+$$' | head -1)
BUF_AGAINST ?= .git\#tag=$(LAST_RELEASE_TAG),recurse_submodules=true

# The Go reference decoder's digest command, used by conformance-update to
# fill graph_sha256 and by conformance-digests-check to verify it. It is
# cmd/scenario-conformance in scenario-proto-go (flags: -manifest PATH, then
# -update or -check), which has no release yet.
# TODO(release): set GO_DECODER_VERSION to the first scenario-proto-go tag.
GO_DECODER_PKG ?= github.com/ImmersiveFusion/scenario-proto-go/cmd/scenario-conformance
GO_DECODER_VERSION ?=

# Changelog fragments (parity row P8), with OpenTelemetry's own tool.
CHLOGGEN_VERSION ?= v0.32.0
CHLOGGEN := $(DOCKER_RUN) go run go.opentelemetry.io/build-tools/chloggen@$(CHLOGGEN_VERSION)
CHLOGGEN_CONFIG := .chloggen/config.yaml

ALL_DOCS := $(shell find . -type f -name '*.md' -not -path './third_party/*' -not -path './.git/*' -not -path './gen/*' -not -path '*/node_modules/*' -not -path '*/bin/*' -not -path '*/obj/*' | sort)

.PHONY: all
all: gen-all lint conformance markdownlint markdown-link-check

# Build the toolchain image and pull the doc-tool images. The toolchain
# build needs no context: every input is pinned inside the Dockerfile.
.PHONY: docker-pull
docker-pull:
	docker build --target toolchain -t $(TOOLCHAIN_IMAGE) - < $(DEPENDENCIES_DOCKERFILE)
	docker pull $(MARKDOWNLINT_IMAGE)
	docker pull $(LYCHEE_IMAGE)
	docker pull $(NODE_IMAGE)

# Generate all implementations.
.PHONY: gen-all
gen-all: gen-go gen-csharp

# Generate Go: immersivefusion/** only (buf.gen.yaml).
.PHONY: gen-go
gen-go:
	rm -rf ./$(PROTO_GEN_GO_DIR)
	mkdir -p ./$(PROTO_GEN_GO_DIR)
	$(BUF) generate --template buf.gen.yaml

# Generate C#: immersivefusion/** plus OTel common, resource and trace
# (buf.gen.csharp.yaml).
.PHONY: gen-csharp
gen-csharp:
	rm -rf ./$(PROTO_GEN_CSHARP_DIR)
	mkdir -p ./$(PROTO_GEN_CSHARP_DIR)
	$(BUF) generate --template buf.gen.csharp.yaml

# Regenerate everything from scratch.
.PHONY: regen
regen:
	rm -rf ./$(GENDIR)
	$(MAKE) gen-all

# A FileDescriptorSet of the whole workspace, for tools/checks.
.PHONY: descriptors
descriptors:
	mkdir -p ./$(GENDIR)
	$(BUF) build --as-file-descriptor-set -o $(DESCRIPTORS)

# buf lint, then the contract checks over the descriptor set: the import
# direction, BaselinePayload/Payload parity, the baseline bans, the enum
# convention and the go_package allowlist.
.PHONY: lint
lint: descriptors
	$(BUF) lint
	$(GO_CHECKS) descriptors -descriptors ../../$(DESCRIPTORS)

# The unit tests of tools/checks.
.PHONY: checks-test
checks-test:
	$(DOCKER_RUN) go -C tools/checks vet ./...
	$(DOCKER_RUN) go -C tools/checks test ./...

# The golden vectors: the manifest shape and self-check, and no drift from
# the generator. The C# decoder runs them in `dotnet test`.
.PHONY: conformance
conformance:
	$(GO_CHECKS) vectors -manifest ../../conformance/manifest.json
	$(GO_VECTORGEN) -check

# Rewrite the vector files from tools/checks/cmd/vectorgen. The manifest
# is edited by hand.
.PHONY: conformance-vectors
conformance-vectors:
	$(GO_VECTORGEN)

# Fill graph_sha256 in conformance/manifest.json from the Go reference
# decoder.
.PHONY: conformance-update
conformance-update:
	@if [ -z "$(GO_DECODER_VERSION)" ]; then \
		echo "conformance-update: GO_DECODER_VERSION is not set; scenario-proto-go has no release yet. Run its cmd/scenario-conformance with -manifest and -update from a checkout instead"; \
		exit 1; \
	fi
	$(DOCKER_RUN) go run $(GO_DECODER_PKG)@$(GO_DECODER_VERSION) -manifest conformance/manifest.json -update

# CI: recompute the digests and fail if a committed one differs, if one is
# missing for a vector the Go reader accepts, or if any vector disagrees with
# expect.go_baseline_strict. Writes nothing. Pre-release (GO_DECODER_VERSION
# unset) it is skipped, and says so; once GO_DECODER_VERSION is set, every
# failure fails the job, including a failure to fetch the command.
.PHONY: conformance-digests-check
conformance-digests-check:
	@if [ -z "$(GO_DECODER_VERSION)" ]; then \
		echo "conformance-digests-check: SKIPPED pre-release: GO_DECODER_VERSION is not set, so scenario-proto-go has no tag to run. The digests were filled from a scenario-proto-go checkout; this check fails instead of skipping once the variable names a tag."; \
	else \
		$(DOCKER_RUN) go run $(GO_DECODER_PKG)@$(GO_DECODER_VERSION) -manifest conformance/manifest.json -check; \
	fi

# The OpenTelemetry submodule: exact upstream URL, pinned at the commit of
# an upstream vX.Y.Z release tag.
.PHONY: submodule-check
submodule-check:
	$(GO_CHECKS) submodule -repo ../..

.PHONY: breaking-change
breaking-change:
	@if [ -z "$(LAST_RELEASE_TAG)" ]; then \
		echo "breaking-change: skipped, there is no x.y.z release tag yet (the parity check in make lint covers the gap)"; \
	else \
		$(BUF) breaking --against '$(BUF_AGAINST)' $(BUF_FLAGS); \
	fi

# Changelog fragments (.chloggen/).
FILENAME ?= $(shell git branch --show-current | tr '/' '-')
.PHONY: chlog-new
chlog-new:
	$(CHLOGGEN) new --config $(CHLOGGEN_CONFIG) --filename $(FILENAME)

.PHONY: chlog-validate
chlog-validate:
	$(CHLOGGEN) validate --config $(CHLOGGEN_CONFIG)

.PHONY: chlog-preview
chlog-preview:
	$(CHLOGGEN) update --config $(CHLOGGEN_CONFIG) --dry

.PHONY: chlog-update
chlog-update:
	@if [ -z "$(VERSION)" ]; then echo "chlog-update: set VERSION=x.y.z"; exit 1; fi
	$(CHLOGGEN) update --config $(CHLOGGEN_CONFIG) --version $(VERSION)

# The mechanical release rows (RELEASING.md): no "[Since next]" left in
# the protos and no changelog fragment left unassembled. Run on the
# release pull request, after chlog-update and the [Since next] stamp.
.PHONY: release-check
release-check:
	@if grep -rn '\[Since next\]' immersivefusion; then echo "release-check: stamp every [Since next] with the release version"; exit 1; fi
	@if ls .chloggen/*.yaml 2>/dev/null | grep -v -e '/TEMPLATE.yaml$$' -e '/config.yaml$$'; then echo "release-check: run make chlog-update VERSION=x.y.z"; exit 1; fi
	@echo "release-check: ok"

.PHONY: markdown-link-check
markdown-link-check:
	docker run --rm \
		--mount 'type=bind,source=$(CURDIR),target=/home/repo' \
		$(LYCHEE_IMAGE) \
		--config home/repo/.lychee.toml \
		--root-dir /home/repo \
		-v \
		home/repo

.PHONY: markdownlint
markdownlint:
	docker run --rm \
		--mount 'type=bind,source=$(CURDIR),target=/workdir' \
		$(MARKDOWNLINT_IMAGE) \
		$(ALL_DOCS)

DOCTOC := docker run --rm -u "$$(id -u):$$(id -g)" -e HOME=/tmp -v "$(CURDIR):/repo" -w /repo $(NODE_IMAGE) \
	npx --yes doctoc@2.5.0

.PHONY: markdown-toc
markdown-toc:
	$(DOCTOC) $(ALL_DOCS) --update-only --mintocitems 1 --toc-pragma-style compact --notitle --entryprefix='-,*,+'

.PHONY: markdown-toc-check
markdown-toc-check:
	$(DOCTOC) $(ALL_DOCS) --update-only --mintocitems 1 --toc-pragma-style compact --notitle --entryprefix='-,*,+' --dryrun
