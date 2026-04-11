# Phase 05 - Guided Beginner Layer

## Goal

Add a simpler layer for non-expert users so they can create and operate common setups without needing to understand all provider and runtime details up front.

## Work

- [x] Define named starter profiles such as Local Quickstart, Durable Local, Small Team Cluster, and Existing Remote Cluster.
- [x] Build a guided profile-to-config translation layer on top of the canonical config model.
- [x] Add safe defaults for storage provider, paths, ports, auth mode, and node role per profile.
- [x] Add progressive disclosure so advanced provider settings stay hidden until requested.
- [x] Add “explain this choice” metadata to profile-generated settings.
- [x] Add dry-run previews for console and web guided flows.
- [x] Add a reversible “advanced mode” handoff so users can continue editing the generated canonical config.

## Completion Criteria

- A non-expert can successfully create a working node or cluster starter config without knowing internal provider keys.
- Advanced users still retain full control after the guided step completes.