# Bản Ollama cho máy KHÔNG có GPU NVIDIA: bỏ thư viện CUDA (~4 GB) khỏi image gốc.
# Build: docker build --pull -t kv-ollama:cpu docker/ollama
# Dùng: đặt OLLAMA_IMAGE=kv-ollama:cpu trong .env. Máy có GPU NVIDIA thì không đặt, giữ image gốc.
FROM ollama/ollama:latest AS full
RUN rm -rf /usr/lib/ollama/cuda_* /usr/lib/ollama/mlx_cuda_*

# Chép sang image rỗng thì dung lượng mới giảm thật (xoá ở layer sau không làm layer trước nhỏ đi).
FROM scratch
COPY --from=full / /
ENV PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin \
    OLLAMA_HOST=0.0.0.0:11434
EXPOSE 11434
ENTRYPOINT ["/bin/ollama"]
CMD ["serve"]
